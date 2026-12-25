using Anichron.Core;
using Anichron.Testing.Time;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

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
    private readonly MockFileSystem fileSystem = new();
    private readonly List<WorkerBeat> beats = [];
    private readonly List<(Instant At, Guid? GivenUp)> stops = [];
    private WorkerPresenceBeat? service;

    public WorkerPresenceBeatTests()
    {
        workerStop = new WorkerStop(
            Substitute.For<IHostApplicationLifetime>(), timeline.Clock, Options.Create(new WorkerSettings()), _ => { });
        fileSystem.AddDirectory(StoragePath.ProxiesRoot);
        Free(50_000_000_000);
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

    private void Free(long bytes)
        => fileSystem.AddDrive("/", new MockDriveData { AvailableFreeSpace = bytes, TotalSize = 100_000_000_000 });

    private void Beats(Func<CancellationToken, Task> beat)
        => store.BeatAsync(Arg.Any<WorkerBeat>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                timeline.Record("beat");
                beats.Add(call.Arg<WorkerBeat>());
                await Task.Yield();
                await beat(call.Arg<CancellationToken>());
            });

    private Task StartAsync(WorkerSettings? settings = null) => StartAsync(fileSystem, settings);

    private async Task StartAsync(IFileSystem proxies, WorkerSettings? settings = null)
    {
        var options = Options.Create(settings ?? new WorkerSettings());
        service = new WorkerPresenceBeat(store, new ProxyDisk(proxies, options), workerState, workerStop, timeline.Clock, options, logger);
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
            new WorkerBeat(Name("mira"), null, started, started + Duration.FromSeconds(45), null),
            new WorkerBeat(Name("mira"), null, later, later + Duration.FromSeconds(45), null));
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
    // The proxy disk
    // ==========================================================================

    [Theory]
    [InlineData(2_000_000_001, null)]
    [InlineData(2_000_000_000, 2_000_000_000L)]
    [InlineData(1_234_567_890, 1_234_567_890L)]
    [InlineData(0, 0L)]
    public async Task ExecuteAsync_ReportsTheFreeBytesOnlyWhileNoMoreThanTheReserveIsFreeAsync(long free, long? reported)
    {
        Free(free);
        await StartAsync(new WorkerSettings { ProxyReserveGigabytes = 2 });

        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        beats.Should().ContainSingle().Which.ShortOfSpaceFreeBytes.Should().Be(reported);
    }

    [Fact]
    public async Task ExecuteAsync_MeasuresTheProxyDiskAtEachBeatAsync()
    {
        Free(1_000_000_000);
        await StartAsync(new WorkerSettings { ProxyReserveGigabytes = 4 });
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));

        Free(50_000_000_000);
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        Free(3_000_000_000);
        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        beats.Select(b => b.ShortOfSpaceFreeBytes).Should().Equal(1_000_000_000, null, 3_000_000_000);
    }

    [Fact]
    public async Task ExecuteAsync_TheMeasurementFails_BeatsWithoutAFigureAndLogsThatOutageOnceAsync()
    {
        var drives = Substitute.For<IDriveInfoFactory>();
        var calls = 0;
        drives.New(StoragePath.ProxiesRoot).Returns(_ => ++calls <= 2
            ? throw new IOException("stale handle")
            : fileSystem.DriveInfo.New(StoragePath.ProxiesRoot));
        var broken = Substitute.For<IFileSystem>();
        broken.DriveInfo.Returns(drives);
        Free(1_000_000_000);
        await StartAsync(broken, new WorkerSettings { ProxyReserveGigabytes = 4 });
        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("beat"), new TimerArmed(Poll));
        beats.Select(b => b.ShortOfSpaceFreeBytes).Should().Equal(null, null, 1_000_000_000);
        logger.Collector.GetSnapshot().Select(e => (e.Level, e.Message, e.Exception?.Message)).Should().Equal(
            (LogLevel.Error, "Measuring the proxy disk failed; will retry at the next poll.", "stale handle"),
            (LogLevel.Debug, "Measuring the proxy disk failed again; will retry at the next poll.", null),
            (LogLevel.Information, "Measuring the proxy disk works again.", null));
    }

    [Fact]
    public async Task ExecuteAsync_TheBeatFailsWhileTheMeasurementWorks_LogsOnlyTheBeatsOutageAsync()
    {
        Beats(_ => throw new InvalidOperationException("db down"));
        await StartAsync();

        await timeline.ExpectAsync(new Called("beat"), new TimerArmed(Poll));
        logger.Collector.GetSnapshot().Select(e => e.Message).Should().Equal(
            "Recording that this Worker runs failed; will retry at the next poll.");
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

        await timeline.ExpectAsync(new Called("stop"), new Finished(TaskStatus.Canceled));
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
        await store.Received(1).StopAsync(Name("mira"), Arg.Any<Instant>(), Arg.Any<Guid?>(), CancellationToken.None);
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
    public async Task GiveUp_DuringABeat_EndsThatBeatThenRecordsTheStopWithoutLoggingAnOutageAsync()
    {
        CancellationToken beat = default;
        Beats(ct =>
        {
            beat = ct;
            return Task.Delay(Timeout.InfiniteTimeSpan, ct);
        });
        await StartAsync();
        await timeline.ExpectAsync(new Called("beat"));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(new TimerArmed(ExitDeadline), new Called("stop"), new Finished(TaskStatus.RanToCompletion));
        beat.IsCancellationRequested.Should().BeTrue();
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

        await timeline.ExpectAsync(new Called("stop"), new Finished(TaskStatus.Canceled));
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
