using Anichron.Testing.Time;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkerPresenceBeatTests : IAsyncDisposable
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Item = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly TimeSpan ExitDeadline = TimeSpan.FromSeconds(5);

    private readonly Timeline timeline = new();
    private readonly IWorkerPresenceStore store = Substitute.For<IWorkerPresenceStore>();
    private readonly WorkerState workerState = new();
    private readonly WorkerStop workerStop;
    private readonly FakeLogger<WorkerPresenceBeat> logger = new();
    private readonly List<WorkerBeat> beats = [];
    private readonly List<(Instant At, Guid? GivenUp)> stops = [];
    private WorkerPresenceBeat? service;

    public WorkerPresenceBeatTests()
    {
        workerStop = new WorkerStop(
            Substitute.For<IHostApplicationLifetime>(), timeline.Clock, Options.Create(new WorkerSettings()), _ => { });
        Beats(_ => Task.CompletedTask);
        store.StopAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                timeline.Record("stop");
                stops.Add((call.ArgAt<Instant>(1), call.ArgAt<Guid?>(2)));
                return Task.CompletedTask;
            });
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        workerStop.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Name(string user) => $"{user}@{Environment.MachineName}";

    private Instant Now => Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow());

    private void Beats(Func<CancellationToken, Task> beat)
        => store.BeatAsync(Arg.Any<WorkerBeat>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                timeline.Record("beat");
                beats.Add(call.Arg<WorkerBeat>());
                await Task.Yield();
                await beat(call.Arg<CancellationToken>());
            });

    private async Task StartAsync(WorkerSettings? settings = null)
    {
        service = new WorkerPresenceBeat(store, workerState, workerStop, timeline.Clock, Options.Create(settings ?? new WorkerSettings()), logger);
        await service.StartAsync(Ct);
        timeline.Watch(service.ExecuteTask!, () => service.StopAsync(CancellationToken.None));
    }

    private Task StopAsync() => service!.StopAsync(Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

    // ==========================================================================
    // Beating
    // ==========================================================================

    [Fact]
    public async Task ExecuteAsync_BeatsAtOnceForALeaseAndAgainEachPollAsync()
    {
        var started = Now;
        await StartAsync(new WorkerSettings { User = "mira", WorkLeaseSeconds = 45 });
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        var later = started + Duration.FromTimeSpan(Poll);
        beats.Should().Equal(
            new WorkerBeat(Name("mira"), null, started, started + Duration.FromSeconds(45)),
            new WorkerBeat(Name("mira"), null, later, later + Duration.FromSeconds(45)));
    }

    [Fact]
    public async Task ExecuteAsync_PollsAtTheConfiguredIntervalAsync()
    {
        await StartAsync(new WorkerSettings { WorkPollIntervalSeconds = 7 });

        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(TimeSpan.FromSeconds(7)));
        beats.Should().ContainSingle().Which.Name.Should().Be(Name("*"));
    }

    [Fact]
    public async Task ExecuteAsync_ReadsTheServedUserAtEachBeatAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        workerState.ResolvedUserId = Mira;
        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        beats.Select(b => b.UserId).Should().Equal(null, Mira);
    }

    [Fact]
    public async Task ExecuteAsync_BeatFails_LogsAnOutageAndBeatsAgainAtTheNextPollAsync()
    {
        var calls = 0;
        Beats(_ => ++calls == 1 ? throw new InvalidOperationException("db down") : Task.CompletedTask);
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        logger.Collector.GetSnapshot().Select(e => (e.Level, e.Message, e.Exception?.Message)).Should().Equal(
            (LogLevel.Error, "Recording that this Worker runs failed; will retry at the next poll.", "db down"),
            (LogLevel.Information, "Recording that this Worker runs works again.", null));
    }

    // ==========================================================================
    // Stopping
    // ==========================================================================

    [Fact]
    public async Task StopAsync_RecordsTheStopAtTheStopTimeAsync()
    {
        await StartAsync(new WorkerSettings { User = "mira" });
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        timeline.Clock.Advance(TimeSpan.FromSeconds(3));

        await StopAsync();

        await timeline.ExpectAsync(new Finished(TaskStatus.Canceled), new Called("stop"));
        await store.Received(1).StopAsync(Name("mira"), Arg.Any<Instant>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        stops.Should().Equal((Now, null));
    }

    // ==========================================================================
    // Giving up
    // ==========================================================================

    [Fact]
    public async Task GiveUp_EndsTheBeatsAndRecordsTheStopWithTheItemAtOnceAsync()
    {
        await StartAsync(new WorkerSettings { User = "mira" });
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        timeline.Clock.Advance(TimeSpan.FromSeconds(3));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(new TimerArmed(ExitDeadline), new Called("stop"), new Finished(TaskStatus.RanToCompletion));
        await store.Received(1).StopAsync(Name("mira"), Arg.Any<Instant>(), Arg.Any<Guid?>(), workerStop.ExitDeadline);
        stops.Should().Equal((Now, Item));
        timeline.Clock.Advance(Poll);
        beats.Should().ContainSingle();
    }

    [Fact]
    public async Task GiveUp_ThenTheHostStops_RecordsNothingMoreAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        workerStop.GiveUp(Item);
        await timeline.ExpectAsync(new TimerArmed(ExitDeadline), new Called("stop"), new Finished(TaskStatus.RanToCompletion));

        await StopAsync();

        stops.Should().Equal((Now, Item));
    }

    [Fact]
    public async Task GiveUp_DuringABeatThatIgnoresItsToken_RecordsTheStopOnlyAfterThatBeatEndedAsync()
    {
        var beatEnds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Beats(_ => beatEnds.Task.WaitAsync(Ct));
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"));

        workerStop.GiveUp(Item);
        await timeline.ExpectAsync(new TimerArmed(ExitDeadline));
        timeline.Unread.Should().BeEmpty();
        beatEnds.SetResult();

        await timeline.ExpectAsync(new Called("stop"), new Finished(TaskStatus.RanToCompletion));
        stops.Should().Equal((Now, Item));
        logger.Collector.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task GiveUp_StopNotRecorded_LogsAWarningAndEndsAsync()
    {
        store.StopAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("db down"));
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(new TimerArmed(ExitDeadline), new Finished(TaskStatus.RanToCompletion));
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Warning && e.Exception!.Message == "db down");
    }

    [Fact]
    public async Task StopAsync_DuringABeat_RecordsTheStopOnlyAfterTheBeatEndedWithoutLoggingAnOutageAsync()
    {
        Beats(ct => Task.Delay(Timeout.InfiniteTimeSpan, ct));
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"));

        await StopAsync();

        await timeline.ExpectAsync(new Finished(TaskStatus.Canceled), new Called("stop"));
        logger.Collector.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task StopAsync_StopNotRecorded_LogsAWarningAndStopsAnywayAsync()
    {
        store.StopAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("db down"));
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        await StopAsync();

        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Warning && e.Exception!.Message == "db down");
    }
}
