using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Anichron.Testing.DependencyInjection;
using Anichron.Testing.Time;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkSchedulerTests : IAsyncDisposable
{
    public sealed record Keyed(string Key) : IWorkPayload
    {
        public static WorkKind Kind => WorkKind.TokenCleanup;

        string IWorkPayload.DedupKey => Key;
    }

    public sealed record Daily(string Key) : IWorkPayload
    {
        public static WorkKind Kind => WorkKind.WorkItemRetention;

        string IWorkPayload.DedupKey => Key;
    }

    private sealed class KeyedSchedule(string key) : WorkSchedule<Keyed>(new Keyed(key));

    private sealed class DailySchedule(string key) : WorkSchedule<Daily>(new Daily(key));

    private sealed class ChangingSource(Func<IReadOnlyList<IWorkSchedule>> current) : IWorkScheduleSource
    {
        public Task<IReadOnlyList<IWorkSchedule>> SchedulesAsync(IServiceProvider services, CancellationToken ct)
            => Task.FromResult(current());
    }

    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    private readonly Timeline timeline = new();
    private readonly string database = Guid.NewGuid().ToString();
    private readonly IWorkItemStore store = Substitute.For<IWorkItemStore>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly IStorageConfigRemovals removals = Substitute.For<IStorageConfigRemovals>();
    private readonly FakeLogger<WorkScheduler> logger = new();
    private WorkScheduler? scheduler;

    public WorkSchedulerTests()
    {
        store.RecoverExpiredLeasesAsync(Arg.Any<Instant>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("recover");
                return Task.CompletedTask;
            });
        removals.CompleteAsync(null, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("complete removals");
                return 0;
            });
        queue.EnqueueAsync(Arg.Any<Keyed>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => Enqueued($"enqueue {call.Arg<Keyed>().Key}"));
        queue.EnqueueAsync(Arg.Any<Daily>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => Enqueued($"enqueue {call.Arg<Daily>().Key}"));
        Interval(WorkKind.TokenCleanup, hours: 1);
        Interval(WorkKind.WorkItemRetention, hours: 24);
    }

    private Enqueued Enqueued(string call)
    {
        timeline.Record(call);
        return new Enqueued(Guid.NewGuid(), Created: true);
    }

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Instant Now => Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow());

    private AnichronDbContext Db() => AnichronDbContexts.InMemory(database);

    private void Interval(WorkKind kind, int hours)
    {
        using var db = Db();
        var row = db.WorkScheduleIntervals.Find(kind);
        if (row is null)
            db.WorkScheduleIntervals.Add(new WorkScheduleInterval { Kind = kind, IntervalHours = hours });
        else
            row.IntervalHours = hours;
        db.SaveChanges();
    }

    private void Item(string key, WorkItemStatus status, Instant? finishedAt = null)
    {
        using var db = Db();
        db.WorkItems.Add(new WorkItem
        {
            Id = Guid.NewGuid(),
            Kind = WorkKind.TokenCleanup,
            Payload = "{}",
            DedupKey = key,
            Status = status,
            FinishedAt = finishedAt,
        });
        db.SaveChanges();
    }

    private async Task StartAsync(params IWorkScheduleSource[] sources)
    {
        scheduler = new WorkScheduler(
            store,
            sources,
            ScopeFactories.Providing(services => services
                .AddSingleton(queue)
                .AddSingleton(removals)
                .AddScoped(_ => Db())
                .AddScoped<IWorkScheduleIntervalReader, EfWorkScheduleIntervalReader>()
                .AddScoped<IScheduleRunReader, EfScheduleRunReader>()),
            timeline.Clock,
            Options.Create(new WorkerSettings()),
            logger);
        await scheduler.StartAsync(Ct);
        timeline.Watch(scheduler.ExecuteTask!, () => scheduler.StopAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ExecuteAsync_Started_RecoversLeasesThenEnqueuesWhatIsDueAsync()
    {
        Item("purge", WorkItemStatus.Succeeded, Now - Duration.FromHours(23));

        await StartAsync(new KeyedSchedule("sweep"), new DailySchedule("purge"));

        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new Called("enqueue sweep"), new TimerArmed(Poll));
        await store.Received(1).RecoverExpiredLeasesAsync(Now, 3, Arg.Any<CancellationToken>());
        await queue.Received(1).EnqueueAsync(new Keyed("sweep"), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_TimesEachScheduleByItsKindsStoredIntervalAsync()
    {
        Item("sweep", WorkItemStatus.Succeeded, Now - Duration.FromHours(2));
        Item("purge", WorkItemStatus.Failed, Now - Duration.FromHours(2));

        await StartAsync(new KeyedSchedule("sweep"), new DailySchedule("purge"));

        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new Called("enqueue sweep"), new TimerArmed(Poll));
    }

    [Theory]
    [InlineData(WorkItemStatus.Queued)]
    [InlineData(WorkItemStatus.Running)]
    public async Task ExecuteAsync_AnItemWithTheKeyIsActive_EnqueuesNothingAsync(WorkItemStatus status)
    {
        Item("sweep", status);

        await StartAsync(new KeyedSchedule("sweep"));

        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task ExecuteAsync_IntervalChanged_FollowsItAtTheNextTickAsync()
    {
        Item("purge", WorkItemStatus.Succeeded, Now - Duration.FromHours(5));
        await StartAsync(new DailySchedule("purge"));
        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new TimerArmed(Poll));
        Interval(WorkKind.WorkItemRetention, hours: 4);

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(
            new TimerFired(Poll), new Called("recover"), new Called("complete removals"), new Called("enqueue purge"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task ExecuteAsync_PollIntervalElapses_TicksAgainAtTheLaterTimeAsync()
    {
        Item("sweep", WorkItemStatus.Succeeded, Now - Duration.FromHours(1) + Duration.FromSeconds(5));
        await StartAsync(new KeyedSchedule("sweep"));
        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(
            new TimerFired(Poll), new Called("recover"), new Called("complete removals"), new Called("enqueue sweep"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task ExecuteAsync_AsksEachSourceForItsSchedulesAtEveryTickAsync()
    {
        IReadOnlyList<IWorkSchedule> current = [new KeyedSchedule("crawl:a")];
        await StartAsync(new ChangingSource(() => current));
        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new Called("enqueue crawl:a"), new TimerArmed(Poll));
        current = [new KeyedSchedule("crawl:a"), new KeyedSchedule("crawl:b")];

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(
            new TimerFired(Poll), new Called("recover"), new Called("complete removals"), new Called("enqueue crawl:a"), new Called("enqueue crawl:b"),
            new TimerArmed(Poll));
    }

    [Fact]
    public async Task WorkSchedule_IsItsOwnOnlySourceAsync()
    {
        var schedule = new KeyedSchedule("sweep");

        (await schedule.SchedulesAsync(Substitute.For<IServiceProvider>(), Ct)).Should().Equal(schedule);
    }

    [Fact]
    public async Task ExecuteAsync_TickFails_LogsAndTicksAgainAtTheNextPollAsync()
    {
        removals.CompleteAsync(null, Arg.Any<CancellationToken>()).Returns(0);
        var calls = 0;
        store.RecoverExpiredLeasesAsync(Arg.Any<Instant>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("recover");
                return ++calls == 1 ? throw new InvalidOperationException("db down") : Task.CompletedTask;
            });
        await StartAsync();
        await timeline.ExpectAsync(new Called("recover"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("recover"), new TimerArmed(Poll));
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task ExecuteAsync_Outages_LogEachFirstFailureAsAnErrorTheRestAtDebugAndEachRecoveryOnceAsync()
    {
        removals.CompleteAsync(null, Arg.Any<CancellationToken>()).Returns(0);
        var calls = 0;
        store.RecoverExpiredLeasesAsync(Arg.Any<Instant>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("recover");
                return ++calls is 2 or 3 or 4 or 7 ? throw new InvalidOperationException("db down") : Task.CompletedTask;
            });
        await StartAsync();
        await timeline.ExpectAsync(new Called("recover"), new TimerArmed(Poll));

        for (var poll = 0; poll < 6; poll++)
        {
            timeline.Clock.Advance(Poll);
            await timeline.ExpectAsync(new TimerFired(Poll), new Called("recover"), new TimerArmed(Poll));
        }

        logger.Collector.GetSnapshot().Select(e => (e.Level, e.Message, e.Exception?.Message)).Should().Equal(
            (LogLevel.Error, "Scheduling work or recovering leases failed; will retry at the next poll.", "db down"),
            (LogLevel.Debug, "Scheduling work or recovering leases failed again; will retry at the next poll.", null),
            (LogLevel.Debug, "Scheduling work or recovering leases failed again; will retry at the next poll.", null),
            (LogLevel.Information, "Scheduling work or recovering leases works again.", null),
            (LogLevel.Error, "Scheduling work or recovering leases failed; will retry at the next poll.", "db down"));
    }

    [Fact]
    public async Task StopAsync_EndsWithoutFaultingAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("recover"), new Called("complete removals"), new TimerArmed(Poll));

        await scheduler!.StopAsync(Ct);

        await timeline.ExpectAsync(new Finished(TaskStatus.Canceled));
    }

    [Fact]
    public void WorkSchedule_TakesItsKeyAndKindFromThePayload()
        => new DailySchedule("purge").Should().BeEquivalentTo(new { DedupKey = "purge", Kind = WorkKind.WorkItemRetention });

    [Fact]
    public void WorkSchedule_PayloadWithoutAKey_IsRejected()
    {
        var act = () => new UnkeyedSchedule();

        act.Should().Throw<InvalidOperationException>().WithMessage("A periodic WorkItemRetention item needs a dedup key.");
    }

    public sealed record Unkeyed : IWorkPayload
    {
        public static WorkKind Kind => WorkKind.WorkItemRetention;
    }

    private sealed class UnkeyedSchedule() : WorkSchedule<Unkeyed>(new Unkeyed());
}
