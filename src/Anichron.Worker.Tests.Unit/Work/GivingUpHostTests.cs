using Anichron.Core.Domain;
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
    private static readonly ClaimedWork Work =
        new(new WorkAttempt(Guid.Parse("33333333-3333-3333-3333-333333333333"), 1), WorkKind.TokenCleanup, "{}");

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
            .Returns(_ => claims.TryDequeue(out var work) ? work : null);
        store.HeartbeatAsync(
                Arg.Any<WorkAttempt>(), Arg.Any<WorkProgress>(), Arg.Any<Instant>(), Arg.Any<Duration>(), Arg.Any<CancellationToken>())
            .Returns(HeartbeatOutcome.CancelRequested);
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

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IHost Build(WorkerStop workerStop)
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Logging.AddProvider(new FakeLoggerProvider(logs));
        builder.Services
            .AddSingleton<TimeProvider>(timeline.Clock)
            .AddSingleton(Options.Create(new WorkerSettings()))
            .AddSingleton(new WorkerState())
            .AddSingleton(workerStop)
            .AddSingleton(store)
            .AddSingleton(presences)
            .AddSingleton(handler)
            .AddSingleton(new WorkHandlerRegistry(
                [
                    WorkHandlerRegistration.For<WorkExecutorTests.Cleanup, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Retention, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Crawl, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Bursts, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Sweep, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Deletion, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Compact, TokenCleanupResult>(),
                    WorkHandlerRegistration.For<WorkExecutorTests.Purge, TokenCleanupResult>(),
                ],
                [
                    typeof(WorkExecutorTests.Cleanup), typeof(WorkExecutorTests.Retention), typeof(WorkExecutorTests.Crawl),
                    typeof(WorkExecutorTests.Bursts), typeof(WorkExecutorTests.Sweep), typeof(WorkExecutorTests.Deletion),
                    typeof(WorkExecutorTests.Compact), typeof(WorkExecutorTests.Purge),
                ]))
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
}
