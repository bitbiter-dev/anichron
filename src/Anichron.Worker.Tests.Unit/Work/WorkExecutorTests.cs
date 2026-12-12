using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.DependencyInjection;
using Anichron.Testing.Time;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkExecutorTests : IAsyncDisposable
{
    public sealed record Cleanup : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.TokenCleanup;
    }

    public sealed record Retention : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.WorkItemRetention;
    }

    public sealed record Crawl : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.Crawl;
    }

    public sealed record Bursts : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.BurstDetection;
    }

    public sealed record Sweep : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.ProxySweep;
    }

    public sealed record Deletion : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.ProxyDeletion;
    }

    public sealed record Compact : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.CompactPreview;
    }

    public sealed record Purge : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.AssetPurge;
    }

    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
    private static readonly Duration Lease = Duration.FromSeconds(60);
    private static readonly TimeSpan SelfStop = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShortSelfStop = TimeSpan.FromSeconds(4.5);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ShortGrace = TimeSpan.FromSeconds(4);

    private readonly Timeline timeline = new();
    private readonly IWorkItemStore store = Substitute.For<IWorkItemStore>();
    private readonly IWorkHandler<Cleanup, TokenCleanupResult> handler = Substitute.For<IWorkHandler<Cleanup, TokenCleanupResult>>();
    private readonly FakeLogger<WorkExecutor> logger = new();
    private readonly Queue<ClaimedWork> queued = new();
    private readonly WorkerState workerState = new();
    private readonly IHostApplicationLifetime lifetime = Substitute.For<IHostApplicationLifetime>();
    private readonly List<TaskCompletionSource<TokenCleanupResult?>> runs = [];
    private CancellationToken handlerToken;
    private IWorkProgress? handlerProgress;
    private WorkExecutor? executor;
    private WorkerStop? workerStop;

    public WorkExecutorTests()
    {
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("claim");
                return queued.TryDequeue(out var work) ? work : null;
            });
        Heartbeats(() => HeartbeatOutcome.Held);
        store.When(s => s.SucceedAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<string?>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
            .Do(_ => timeline.Record("succeed"));
        store.When(s => s.FailAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
            .Do(_ => timeline.Record("fail"));
        store.When(s => s.CancelAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<string?>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
            .Do(_ => timeline.Record("cancel"));
        store.When(s => s.ReleaseAsync(Arg.Any<WorkAttempt>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
            .Do(_ => timeline.Record("release"));
        lifetime.When(l => l.StopApplication()).Do(_ => timeline.Record("stop application"));
        handler.RunAsync(Arg.Any<Cleanup>(), Arg.Any<WorkRun>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                handlerProgress = call.Arg<WorkRun>().Progress;
                handlerToken = call.Arg<CancellationToken>();
                var run = new TaskCompletionSource<TokenCleanupResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
                handlerToken.Register(() => run.TrySetCanceled(handlerToken));
                runs.Add(run);
                timeline.Record("run");
                return run.Task;
            });
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        workerStop?.Dispose();
    }

    internal static WorkHandlerRegistry Registry()
        => new(
            [
                WorkHandlerRegistration.For<Cleanup, TokenCleanupResult>(), WorkHandlerRegistration.For<Retention, TokenCleanupResult>(),
                WorkHandlerRegistration.For<Crawl, TokenCleanupResult>(), WorkHandlerRegistration.For<Bursts, TokenCleanupResult>(),
                WorkHandlerRegistration.For<Sweep, TokenCleanupResult>(), WorkHandlerRegistration.For<Deletion, TokenCleanupResult>(),
                WorkHandlerRegistration.For<Compact, TokenCleanupResult>(),
                WorkHandlerRegistration.For<Purge, TokenCleanupResult>(),
            ],
            [typeof(Cleanup), typeof(Retention), typeof(Crawl), typeof(Bursts), typeof(Sweep), typeof(Deletion), typeof(Compact), typeof(Purge)]);

    private void Heartbeats(Func<HeartbeatOutcome> beat)
        => store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                timeline.Record("heartbeat");
                await Task.Yield();
                return beat();
            });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Instant Now => Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow());

    internal static ClaimedWork Work(int attempt = 1)
        => new(new WorkAttempt(Guid.Parse("33333333-3333-3333-3333-333333333333"), attempt), WorkKind.TokenCleanup, "{}");

    private Task StartAsync(params ClaimedWork[] items) => StartAsync(new WorkerSettings(), items);

    private async Task StartAsync(WorkerSettings settings, params ClaimedWork[] items)
    {
        foreach (var item in items)
            queued.Enqueue(item);
        workerStop = new WorkerStop(lifetime, timeline.Clock, Options.Create(settings), _ => { });
        executor = new WorkExecutor(
            store, Registry(), workerState, workerStop, ScopeFactories.Providing(services => services.AddSingleton(handler)),
            timeline.Clock, Options.Create(settings), logger);
        await executor.StartAsync(Ct);
        timeline.Watch(executor.ExecuteTask!, () => executor.StopAsync(CancellationToken.None));
    }

    private Task StopAsync() => executor!.StopAsync(Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

    private async Task StartRunningAsync()
    {
        await StartAsync(Work());
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(SelfStop), new TimerArmed(Heartbeat), new Called("run"));
    }

    private static TimelineEvent[] Beat()
        => [new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"), new TimerArmed(Heartbeat)];

    // ==========================================================================
    // Claiming
    // ==========================================================================

    [Fact]
    public async Task ExecuteAsync_NothingQueued_ClaimsAgainAfterThePollIntervalAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("claim"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task ExecuteAsync_ClaimsAsThisWorkerWithTheConfiguredLeaseAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        await store.Received(1).ClaimAsync($"*@{Environment.MachineName}", null, Now, Lease, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ClaimsForTheUserResolvedAtThatMomentAsync()
    {
        var mira = Guid.Parse("44444444-4444-4444-4444-444444444444");
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        workerState.ResolvedUserId = mira;
        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("claim"), new TimerArmed(Poll));
        store.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IWorkItemStore.ClaimAsync))
            .Select(call => (Guid?)call.GetArguments()[1])
            .Should().Equal(null, mira);
    }

    [Fact]
    public async Task ExecuteAsync_ClaimFails_LogsAndClaimsAgainAtTheNextPollAsync()
    {
        var calls = 0;
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns<ClaimedWork?>(_ =>
            {
                timeline.Record("claim");
                return ++calls == 1 ? throw new InvalidOperationException("db down") : null;
            });
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(new TimerFired(Poll), new Called("claim"), new TimerArmed(Poll));
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task ExecuteAsync_Outages_LogEachFirstFailureAsAnErrorTheRestAtDebugAndEachRecoveryOnceAsync()
    {
        var calls = 0;
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns<ClaimedWork?>(_ =>
            {
                timeline.Record("claim");
                return ++calls is 2 or 3 or 4 or 7 ? throw new InvalidOperationException("db down") : null;
            });
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        for (var poll = 0; poll < 6; poll++)
        {
            timeline.Clock.Advance(Poll);
            await timeline.ExpectAsync(new TimerFired(Poll), new Called("claim"), new TimerArmed(Poll));
        }

        logger.Collector.GetSnapshot().Select(e => (e.Level, e.Message, e.Exception?.Message)).Should().Equal(
            (LogLevel.Error, "Claiming or finishing work failed; will retry at the next poll.", "db down"),
            (LogLevel.Debug, "Claiming or finishing work failed again; will retry at the next poll.", null),
            (LogLevel.Debug, "Claiming or finishing work failed again; will retry at the next poll.", null),
            (LogLevel.Information, "Claiming or finishing work works again.", null),
            (LogLevel.Error, "Claiming or finishing work failed; will retry at the next poll.", "db down"));
    }

    [Fact]
    public async Task ExecuteAsync_RecoveryWhoseFirstClaimStartsAnItem_LogsTheRecoveryBeforeTheItemEndsAsync()
    {
        var calls = 0;
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("claim");
                if (++calls == 1)
                    throw new InvalidOperationException("db down");
                return queued.TryDequeue(out var work) ? work : null;
            });
        await StartAsync(Work());
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        timeline.Clock.Advance(Poll);

        await timeline.ExpectAsync(
            new TimerFired(Poll), new Called("claim"), new TimerArmed(SelfStop), new TimerArmed(Heartbeat), new Called("run"));
        logger.Collector.LatestRecord.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Information
            && e.Message == "Claiming or finishing work works again.");
    }

    [Fact]
    public async Task ExecuteAsync_TwoItemsQueued_RunsThemOneAtATimeAsync()
    {
        await StartAsync(Work(), Work(attempt: 2));
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(SelfStop), new TimerArmed(Heartbeat), new Called("run"));

        runs[0].SetResult(null);

        await timeline.ExpectAsync(
            new Called("succeed"), new Called("claim"), new TimerArmed(SelfStop), new TimerArmed(Heartbeat), new Called("run"));
        runs[1].SetResult(null);
        await timeline.ExpectAsync(new Called("succeed"), new Called("claim"), new TimerArmed(Poll));
    }

    // ==========================================================================
    // Heartbeat
    // ==========================================================================

    [Fact]
    public async Task ExecuteAsync_Running_HeartbeatsAtTheIntervalAsync()
    {
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();

        timeline.Clock.Advance(TimeSpan.FromTicks(1));
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
    }

    [Fact]
    public async Task ExecuteAsync_Heartbeat_ExtendsTheLeaseAndSendsTheReportedProgressAsync()
    {
        await StartRunningAsync();
        handlerProgress!.Report(3, 8);

        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(Beat());
        await store.Received(1).HeartbeatAsync(
            Work().Attempt, new WorkProgress(3, 8), Now, Lease, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatFails_LogsAndKeepsHeartbeatingAsync()
    {
        var beats = 0;
        Heartbeats(() => ++beats == 1 ? throw new InvalidOperationException("db down") : HeartbeatOutcome.Held);
        await StartRunningAsync();

        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(Beat());
        handlerToken.IsCancellationRequested.Should().BeFalse();
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatFenced_CancelsTheHandlerAndWritesNothingMoreAsync()
    {
        Heartbeats(() => HeartbeatOutcome.Lost);
        await StartRunningAsync();

        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(
            new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"), new TimerArmed(Grace), new Called("claim"),
            new TimerArmed(Poll));
        handlerToken.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_FencedHandlerFinishesAnyway_WritesNothingAsync()
    {
        var fenced = false;
        Heartbeats(() =>
        {
            fenced = runs[0].TrySetResult(new TokenCleanupResult(1));
            return HeartbeatOutcome.Lost;
        });
        await StartRunningAsync();

        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(
            new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"), new TimerArmed(Grace), new Called("claim"),
            new TimerArmed(Poll));
        fenced.Should().BeTrue();
    }

    // ==========================================================================
    // Self-stop
    // ==========================================================================

    private async Task StartRunningWithAShortLeaseAsync()
    {
        await StartAsync(new WorkerSettings { WorkHeartbeatSeconds = 2, WorkLeaseSeconds = 9, WorkCancelGraceSeconds = 4 }, Work());
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(ShortSelfStop), new TimerArmed(Heartbeat), new Called("run"));
    }

    private void HeartbeatsFail()
        => Heartbeats(() => throw new InvalidOperationException("db down"));

    private void HeartbeatsNeverAnswer()
        => store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("heartbeat");
                var never = new TaskCompletionSource<HeartbeatOutcome>();
                return never.Task;
            });

    private async Task ExpectSelfStoppedAsync()
    {
        await timeline.ExpectAsync(new TimerFired(ShortSelfStop), new TimerArmed(ShortGrace), new Called("claim"), new TimerArmed(Poll));
        handlerToken.IsCancellationRequested.Should().BeTrue();
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Warning && e.Message.Contains("stopped itself"))
            .Which.Message.Should().Be(
                $"Work item {Work().Attempt.Id} stopped itself: no heartbeat reached the database for half a lease, so its lease may already be recovered by another Worker; this attempt wrote nothing more.");
        store.ReceivedCalls().Select(call => call.GetMethodInfo().Name)
            .Should().OnlyContain(name => name == nameof(IWorkItemStore.ClaimAsync) || name == nameof(IWorkItemStore.HeartbeatAsync));
    }

    private TaskCompletionSource<ClaimedWork?> ClaimAnswersWhenTold()
    {
        var answer = new TaskCompletionSource<ClaimedWork?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var claims = 0;
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                timeline.Record("claim");
                await Task.Yield();
                return ++claims == 1 ? await answer.Task.WaitAsync(call.Arg<CancellationToken>()) : null;
            });
        return answer;
    }

    [Fact]
    public async Task ExecuteAsync_AClaimThatAnswersLate_StopsItselfHalfALeaseAfterTheClaimWasSentAsync()
    {
        var answer = ClaimAnswersWhenTold();
        var sent = Now;
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"));

        timeline.Clock.Advance(TimeSpan.FromSeconds(10));
        answer.SetResult(Work());

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(20)), new TimerArmed(Heartbeat), new Called("run"));
        await store.Received(1).ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), sent, Lease, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_AClaimThatAnswersAfterHalfALease_StopsItselfAtOnceAsync()
    {
        var answer = ClaimAnswersWhenTold();
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"));

        timeline.Clock.Advance(SelfStop + TimeSpan.FromSeconds(1));
        answer.SetResult(Work());

        await timeline.ExpectAsync(
            new TimerArmed(Grace), new TimerArmed(Heartbeat), new Called("run"), new Called("claim"), new TimerArmed(Poll));
        handlerToken.IsCancellationRequested.Should().BeTrue();
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Message.Should().Contain("stopped itself");
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatsFailForHalfALease_CancelsTheHandlerThenAndWritesNothingAsync()
    {
        HeartbeatsFail();
        await StartRunningWithAShortLeaseAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());

        timeline.Clock.Advance(ShortSelfStop - (Heartbeat * 2) - TimeSpan.FromTicks(1));
        handlerToken.IsCancellationRequested.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectSelfStoppedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_AHeartbeatSucceeds_RestartsTheHalfLeaseFromThereAsync()
    {
        var beats = 0;
        Heartbeats(() => ++beats == 2 ? HeartbeatOutcome.Held : throw new InvalidOperationException("db down"));
        await StartRunningWithAShortLeaseAsync();
        for (var beat = 0; beat < 4; beat++)
        {
            timeline.Clock.Advance(Heartbeat);
            await timeline.ExpectAsync(Beat());
        }

        timeline.Clock.Advance((Heartbeat * 2) + ShortSelfStop - (Heartbeat * 4) - TimeSpan.FromTicks(1));
        handlerToken.IsCancellationRequested.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectSelfStoppedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_ASlowHeartbeatSucceeds_RestartsTheHalfLeaseFromWhenItWasSentAsync()
    {
        var slow = new TaskCompletionSource<HeartbeatOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var beats = 0;
        store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                timeline.Record("heartbeat");
                return ++beats == 1 ? slow.Task : throw new InvalidOperationException("db down");
            });
        await StartRunningWithAShortLeaseAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));
        slow.SetResult(HeartbeatOutcome.Held);
        await timeline.ExpectAsync(new TimerArmed(Heartbeat));
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());

        var now = (Heartbeat * 2) + TimeSpan.FromSeconds(1);
        timeline.Clock.Advance(Heartbeat + ShortSelfStop - now - TimeSpan.FromTicks(1));
        handlerToken.IsCancellationRequested.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectSelfStoppedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatNeverAnswers_StillCancelsTheHandlerAtHalfALeaseAsync()
    {
        HeartbeatsNeverAnswer();
        await StartRunningWithAShortLeaseAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));

        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat));

        timeline.Clock.Advance(ShortSelfStop - (Heartbeat * 2));

        await ExpectSelfStoppedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatNeverAnswers_GivesUpOnItAfterOneIntervalAndBeatsAgainAsync()
    {
        HeartbeatsNeverAnswer();
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));

        timeline.Clock.Advance(Heartbeat - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat));
        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Warning)
            .Which.Exception.Should().BeAssignableTo<OperationCanceledException>();
        await StopWhileAHeartbeatHangsAsync();
    }

    [Fact]
    public async Task ExecuteAsync_HeartbeatCallIsLimitedToOneIntervalAsync()
    {
        HeartbeatsNeverAnswer();
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));

        var token = (CancellationToken)store.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(IWorkItemStore.HeartbeatAsync)).GetArguments()[4]!;
        token.IsCancellationRequested.Should().BeFalse();
        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat));
        token.IsCancellationRequested.Should().BeTrue();
    }

    private Task StopWhileAHeartbeatHangsAsync()
    {
        var stopping = executor!.StopAsync(Ct);
        timeline.Clock.Advance(Heartbeat);
        return stopping.WaitAsync(Timeline.DefaultSilenceLimit, Ct);
    }

    [Fact]
    public async Task StopAsync_WhileAHeartbeatHangs_ReleasesTheItemOnceTheHeartbeatsLimitIsReachedAsync()
    {
        HeartbeatsNeverAnswer();
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));

        await StopWhileAHeartbeatHangsAsync();

        await store.Received(1).ReleaseAsync(Work().Attempt, Arg.Any<Instant>(), CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_SelfStoppedHandlerFinishesAnyway_WritesNothingAsync()
    {
        HeartbeatsFail();
        HandlerWindsDownOnlyWhenTold();
        await StartRunningWithAShortLeaseAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(ShortSelfStop - (Heartbeat * 2));
        await timeline.ExpectAsync(new TimerFired(ShortSelfStop), new TimerArmed(ShortGrace));

        runs[0].SetResult(new TokenCleanupResult(1));

        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));
        await store.DidNotReceive().SucceedAsync(
            Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<string?>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // Cancel requests
    // ==========================================================================

    private void HeartbeatsReportACancelRequest()
        => Heartbeats(() => HeartbeatOutcome.CancelRequested);

    private void HandlerWindsDownOnlyWhenTold()
        => handler.RunAsync(Arg.Any<Cleanup>(), Arg.Any<WorkRun>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                handlerProgress = call.Arg<WorkRun>().Progress;
                handlerToken = call.Arg<CancellationToken>();
                var run = new TaskCompletionSource<TokenCleanupResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
                runs.Add(run);
                timeline.Record("run");
                return run.Task;
            });

    private static TimelineEvent[] BeatThatStartsTheGrace(TimeSpan grace)
        => [new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"), new TimerArmed(grace), new TimerArmed(Heartbeat)];

    private async Task CancelRequestedWhileRunningAsync()
    {
        HeartbeatsReportACancelRequest();
        HandlerWindsDownOnlyWhenTold();
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(BeatThatStartsTheGrace(Grace));
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequested_CancelsTheHandlerAndKeepsHoldingTheLeaseAsync()
    {
        await CancelRequestedWhileRunningAsync();

        handlerToken.IsCancellationRequested.Should().BeTrue();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        runs[0].SetCanceled(handlerToken);
        await timeline.ExpectAsync(new Called("cancel"), new Called("claim"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequestedAndHandlerStops_CancelsTheItemWithItsLastProgressAsync()
    {
        await CancelRequestedWhileRunningAsync();
        handlerProgress!.Report(4, null);

        runs[0].SetCanceled(handlerToken);

        await timeline.ExpectAsync(new Called("cancel"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).CancelAsync(
            Work().Attempt, new WorkProgress(4, null), null, Now, CancellationToken.None);
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Information)
            .Which.Message.Should().Be($"Work item {Work().Attempt.Id} was cancelled at an admin's request.");
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequestedButHandlerReturnsASummary_KeepsItAsThePartialResultAsync()
    {
        await CancelRequestedWhileRunningAsync();

        runs[0].SetResult(new TokenCleanupResult(2));

        await timeline.ExpectAsync(new Called("cancel"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).CancelAsync(
            Work().Attempt, WorkProgress.None, /*lang=json,strict*/ """{"deleted":2}""", Now, CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequestedButHandlerFails_FailsTheItemAsync()
    {
        await CancelRequestedWhileRunningAsync();

        runs[0].SetException(new InvalidOperationException("boom"));

        await timeline.ExpectAsync(new Called("fail"), new Called("claim"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task StopAsync_AfterACancelRequest_CancelsTheItemInsteadOfReleasingItAsync()
    {
        await CancelRequestedWhileRunningAsync();

        var stopping = StopAsync();
        runs[0].SetCanceled(handlerToken);
        await stopping;

        await timeline.ExpectAsync(new Called("cancel"), new Called("claim"), new Finished(TaskStatus.Canceled));
        await store.DidNotReceive().ReleaseAsync(Arg.Any<WorkAttempt>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequestedThenFenced_WritesNothingAsync()
    {
        var beats = 0;
        Heartbeats(() => ++beats == 1 ? HeartbeatOutcome.CancelRequested : HeartbeatOutcome.Lost);
        HandlerWindsDownOnlyWhenTold();
        await StartRunningAsync();
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(BeatThatStartsTheGrace(Grace));

        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));
        runs[0].SetCanceled(handlerToken);

        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));
    }

    // ==========================================================================
    // Giving up
    // ==========================================================================

    private static readonly TimeSpan FiveSeconds = TimeSpan.FromSeconds(5);

    private async Task StartRunningAHandlerThatIgnoresItsTokenAsync(WorkerSettings settings, TimeSpan selfStop)
    {
        HandlerWindsDownOnlyWhenTold();
        await StartAsync(settings, Work());
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(selfStop), new TimerArmed(Heartbeat), new Called("run"));
    }

    private async Task ExpectGaveUpAsync(TimeSpan grace, string trigger, TimeSpan exitDeadline)
    {
        await timeline.ExpectAsync(
            new TimerFired(grace), new TimerArmed(exitDeadline), new Called("stop application"), new Finished(TaskStatus.RanToCompletion));
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Critical)
            .Which.Message.Should().Be(
                $"Work item {Work().Attempt.Id} (TokenCleanup) did not stop within {grace.TotalSeconds} s after {trigger}. This Worker gave it up, wrote nothing more about it, and stops; its restart policy must start it again.");
        workerStop!.GivenUp.Should().Be(Work().Attempt.Id);
        workerStop.ExitCode.Should().Be(1);
        store.ReceivedCalls().Select(call => call.GetMethodInfo().Name)
            .Should().OnlyContain(name => name == nameof(IWorkItemStore.ClaimAsync) || name == nameof(IWorkItemStore.HeartbeatAsync));
        var heartbeats = store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IWorkItemStore.HeartbeatAsync));

        timeline.Clock.Advance(Poll + Heartbeat);

        timeline.Unread.Should().BeSubsetOf([new TimerFired(exitDeadline)]);
        store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IWorkItemStore.HeartbeatAsync)).Should().Be(heartbeats);
    }

    [Fact]
    public async Task ExecuteAsync_CancelRequestedButTheHandlerKeepsRunning_GivesUpTheGraceAfterTheFirstRequestAsync()
    {
        HeartbeatsReportACancelRequest();
        await StartRunningAHandlerThatIgnoresItsTokenAsync(new WorkerSettings { WorkCancelGraceSeconds = 5 }, SelfStop);
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(BeatThatStartsTheGrace(FiveSeconds));
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());

        timeline.Clock.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        lifetime.DidNotReceive().StopApplication();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectGaveUpAsync(FiveSeconds, "CancelRequest", TimeSpan.FromSeconds(12.5));
    }

    [Fact]
    public async Task ExecuteAsync_SelfStoppedButTheHandlerKeepsRunning_GivesUpTheGraceAfterTheSelfStopAsync()
    {
        HeartbeatsFail();
        await StartRunningAHandlerThatIgnoresItsTokenAsync(
            new WorkerSettings { WorkHeartbeatSeconds = 2, WorkLeaseSeconds = 9, WorkCancelGraceSeconds = 4 }, ShortSelfStop);
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(ShortSelfStop - (Heartbeat * 2));
        await timeline.ExpectAsync(new TimerFired(ShortSelfStop), new TimerArmed(ShortGrace));
        timeline.Clock.Advance(TimeSpan.FromSeconds(1.5));
        await timeline.ExpectAsync(Beat());
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());

        timeline.Clock.Advance(TimeSpan.FromSeconds(0.5) - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectGaveUpAsync(ShortGrace, "SelfStop", TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public async Task ExecuteAsync_LostButTheHandlerKeepsRunning_GivesUpTheGraceAfterTheLostHeartbeatAsync()
    {
        Heartbeats(() => HeartbeatOutcome.Lost);
        await StartRunningAHandlerThatIgnoresItsTokenAsync(new WorkerSettings(), SelfStop);
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"), new TimerArmed(Grace));

        timeline.Clock.Advance(Grace - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectGaveUpAsync(Grace, "LostLease", FiveSeconds);
    }

    [Fact]
    public async Task ExecuteAsync_ALaterTrigger_DoesNotRestartTheGraceAsync()
    {
        var grace = TimeSpan.FromSeconds(3.9);
        var answer = new TaskCompletionSource<HeartbeatOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var beats = 0;
        store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                timeline.Record("heartbeat");
                await Task.Yield();
                return ++beats == 1
                    ? await answer.Task.WaitAsync(call.Arg<CancellationToken>())
                    : throw new InvalidOperationException("db down");
            });
        await StartRunningAHandlerThatIgnoresItsTokenAsync(
            new WorkerSettings { WorkHeartbeatSeconds = 2, WorkLeaseSeconds = 9, WorkCancelGraceSeconds = 3.9 }, ShortSelfStop);
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(1.9));
        answer.SetResult(HeartbeatOutcome.CancelRequested);
        await timeline.ExpectAsync(new TimerArmed(grace), new TimerArmed(Heartbeat));
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(Beat());

        timeline.Clock.Advance(TimeSpan.FromSeconds(0.6));
        await timeline.ExpectAsync(new TimerFired(ShortSelfStop));
        timeline.Clock.Advance(TimeSpan.FromSeconds(1.3) - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await ExpectGaveUpAsync(grace, "CancelRequest", TimeSpan.FromSeconds(0.3));
    }

    [Fact]
    public async Task ExecuteAsync_GraceEndsDuringAHeartbeat_AbandonsThatHeartbeatAndGivesUpAtOnceAsync()
    {
        var threeSeconds = TimeSpan.FromSeconds(3);
        var beats = 0;
        CancellationToken hanging = default;
        store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var beat = ++beats;
                var token = call.Arg<CancellationToken>();
                if (beat > 1)
                    hanging = token;
                timeline.Record("heartbeat");
                await Task.Yield();
                if (beat > 1)
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return HeartbeatOutcome.CancelRequested;
            });
        await StartRunningAHandlerThatIgnoresItsTokenAsync(new WorkerSettings { WorkCancelGraceSeconds = 3 }, SelfStop);
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(BeatThatStartsTheGrace(threeSeconds));
        timeline.Clock.Advance(Heartbeat);
        await timeline.ExpectAsync(new TimerFired(Heartbeat), new TimerArmed(Heartbeat), new Called("heartbeat"));

        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        await ExpectGaveUpAsync(threeSeconds, "CancelRequest", TimeSpan.FromSeconds(13.5));
        hanging.IsCancellationRequested.Should().BeTrue();
        logger.Collector.GetSnapshot().Should().NotContain(e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ExecuteAsync_HandlerStopsWithinTheGrace_EndsTheGraceAndKeepsClaimingAsync()
    {
        await CancelRequestedWhileRunningAsync();
        runs[0].SetCanceled(handlerToken);
        await timeline.ExpectAsync(new Called("cancel"), new Called("claim"), new TimerArmed(Poll));

        timeline.Clock.Advance(Grace);

        timeline.Unread.Should().NotContain(new TimerFired(Grace));
        lifetime.DidNotReceive().StopApplication();
        workerStop!.GivenUp.Should().BeNull();
        workerStop.ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_NoTrigger_NeverGivesUpAHandlerThatKeepsRunningAsync()
    {
        await StartRunningAHandlerThatIgnoresItsTokenAsync(new WorkerSettings { WorkCancelGraceSeconds = 1 }, SelfStop);

        timeline.Clock.Advance(Heartbeat);

        await timeline.ExpectAsync(Beat());
        timeline.Unread.Should().BeEmpty();
        handlerToken.IsCancellationRequested.Should().BeFalse();
        runs[0].SetResult(null);
        await timeline.ExpectAsync(new Called("succeed"), new Called("claim"), new TimerArmed(Poll));
    }

    // ==========================================================================
    // Outcomes
    // ==========================================================================

    [Fact]
    public async Task ExecuteAsync_HandlerSucceeds_StoresItsResultAndFinalProgressAsync()
    {
        await StartRunningAsync();
        handlerProgress!.Report(3, 3);

        runs[0].SetResult(new TokenCleanupResult(3));

        await timeline.ExpectAsync(new Called("succeed"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).SucceedAsync(
            Work().Attempt, new WorkProgress(3, 3), /*lang=json,strict*/ """{"deleted":3}""", Now, CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_HandlerReturnsNoResult_StoresNoneAsync()
    {
        await StartRunningAsync();

        runs[0].SetResult(null);

        await timeline.ExpectAsync(new Called("succeed"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).SucceedAsync(Work().Attempt, WorkProgress.None, null, Now, CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_HandlerThrows_FailsTheItemWithTheErrorAndLastProgressAsync()
    {
        await StartRunningAsync();
        handlerProgress!.Report(1, null);

        runs[0].SetException(new InvalidOperationException("boom"));

        await timeline.ExpectAsync(new Called("fail"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).FailAsync(
            Work().Attempt, new WorkProgress(1, null), "InvalidOperationException: boom", Now, CancellationToken.None);
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task ExecuteAsync_HandlerCancelsItselfWithoutAShutdown_FailsTheItemAsync()
    {
        await StartRunningAsync();

        runs[0].SetCanceled(CancellationToken.None);

        await timeline.ExpectAsync(new Called("fail"), new Called("claim"), new TimerArmed(Poll));
        await store.Received(1).FailAsync(
            Work().Attempt, WorkProgress.None, "TaskCanceledException: A task was canceled.", Now, CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_HandlerThrowsSynchronously_FailsTheItemAsync()
    {
        handler.RunAsync(Arg.Any<Cleanup>(), Arg.Any<WorkRun>(), Arg.Any<CancellationToken>())
            .Returns<TokenCleanupResult?>(_ =>
            {
                timeline.Record("run");
                throw new InvalidOperationException("bad payload");
            });
        await StartAsync(Work());

        await timeline.ExpectAsync(
            new Called("claim"), new TimerArmed(SelfStop), new TimerArmed(Heartbeat), new Called("run"), new Called("fail"),
            new Called("claim"), new TimerArmed(Poll));
    }

    [Fact]
    public async Task StopAsync_WhileRunning_CancelsTheHandlerAndReleasesTheItemAsync()
    {
        await StartRunningAsync();

        await StopAsync();

        await timeline.ExpectAsync(new Called("release"), new Finished(TaskStatus.Canceled));
        handlerToken.IsCancellationRequested.Should().BeTrue();
        await store.Received(1).ReleaseAsync(Work().Attempt, Now, CancellationToken.None);
    }

    [Fact]
    public async Task StopAsync_WhileWaitingToPoll_EndsWithoutFaultingAsync()
    {
        await StartAsync();
        await timeline.ExpectAsync(new Called("claim"), new TimerArmed(Poll));

        await StopAsync();

        await timeline.ExpectAsync(new Finished(TaskStatus.Canceled));
    }
}
