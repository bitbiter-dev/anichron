using Anichron.Core.Work;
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

public sealed class GivingUpHostTests : IAsyncDisposable
{
    private static ClaimedWork Work => WorkExecutorTests.Work();

    private readonly Timeline timeline = new();
    private readonly IWorkItemStore store = Substitute.For<IWorkItemStore>();
    private readonly IWorkerPresenceStore presences = Substitute.For<IWorkerPresenceStore>();
    private readonly IWorkHandler<WorkExecutorTests.Cleanup, TokenCleanupResult> handler = Substitute.For<IWorkHandler<WorkExecutorTests.Cleanup, TokenCleanupResult>>();
    private readonly FakeLogCollector logs = new();
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<(Guid? GivenUp, bool Cancelled)> stopped =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public GivingUpHostTests()
    {
        var claims = new Queue<ClaimedWork?>([Work]);
        store.ClaimAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Yield();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return claims.TryDequeue(out var work) ? work : null;
            });
        presences.BeatAsync(Arg.Any<WorkerBeat>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Yield();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
            });
        Heartbeats(HeartbeatOutcome.CancelRequested);
        handler.RunAsync(Arg.Any<WorkExecutorTests.Cleanup>(), Arg.Any<WorkRun>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                call.Arg<CancellationToken>().Register(() => cancelled.TrySetResult());
                started.TrySetResult();
                var never = new TaskCompletionSource<TokenCleanupResult?>();
                return never.Task;
            });
        presences.StopAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                stopped.TrySetResult((call.ArgAt<Guid?>(2), call.ArgAt<CancellationToken>(3).IsCancellationRequested));
                return Task.CompletedTask;
            });
    }

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private void Heartbeats(HeartbeatOutcome outcome)
        => store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await Task.Yield();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return outcome;
            });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IHost Build(WorkerStop workerStop, TimeSpan? shutdownTimeout = null)
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        if (shutdownTimeout is { } timeout)
            builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = timeout);
        builder.Logging.AddProvider(new FakeLoggerProvider(logs));
        builder.Services
            .AddSingleton<TimeProvider>(timeline.Clock)
            .AddSingleton(Options.Create(new WorkerSettings()))
            .AddSingleton(new WorkerState())
            .AddSingleton(workerStop)
            .AddSingleton(store)
            .AddSingleton(presences)
            .AddSingleton(handler)
            .AddSingleton(WorkExecutorTests.Registry())
            .AddHostedService<WorkerPresenceBeat>()
            .AddHostedService<WorkExecutor>();
        return builder.Build();
    }

    [Fact]
    public async Task AnItemGivenUp_StopsTheHostWithoutWaitingOutItsShutdownAndRecordsTheItemAtTheStopAsync()
    {
        var workerStop = new WorkerStop();
        using var host = Build(workerStop);
        var running = host.RunAsync(Ct);
        await started.Task.WaitAsync(Timeline.DefaultSilenceLimit, Ct);
        timeline.Clock.Advance(TimeSpan.FromSeconds(2));
        await cancelled.Task.WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        timeline.Clock.Advance(TimeSpan.FromSeconds(20));

        await running.WaitAsync(Timeline.DefaultSilenceLimit, Ct);
        (await stopped.Task.WaitAsync(Timeline.DefaultSilenceLimit, Ct)).Should().Be((Work.Attempt.Id, false));
        workerStop.ExitCode.Should().Be(1);
        logs.GetSnapshot().Where(e => e.Level >= LogLevel.Error).Select(e => (e.Level, e.Category))
            .Should().Equal((LogLevel.Critical, typeof(WorkExecutor).FullName));
    }

    [Fact]
    public async Task AHandlerThatIgnoresTheShutdown_HoldsTheHostUntilItsShutdownTimeoutSoThePresenceStopGetsACancelledTokenAsync()
    {
        Heartbeats(HeartbeatOutcome.Held);
        using var host = Build(new WorkerStop(), shutdownTimeout: TimeSpan.Zero);
        await host.StartAsync(Ct);
        await started.Task.WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        await host.StopAsync(Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopped.Task.WaitAsync(Timeline.DefaultSilenceLimit, Ct)).Should().Be((null, true));
        cancelled.Task.IsCompleted.Should().BeTrue();
    }
}
