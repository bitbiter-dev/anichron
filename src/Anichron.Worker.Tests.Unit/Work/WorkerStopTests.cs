using Anichron.Testing.Time;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkerStopTests : IAsyncDisposable
{
    private static readonly Guid Item = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly Timeline timeline = new();
    private readonly IHostApplicationLifetime lifetime = Substitute.For<IHostApplicationLifetime>();
    private readonly List<int> exits = [];
    private readonly CancellationTokenSource host = new();
    private readonly WorkerStop workerStop;

    public WorkerStopTests()
    {
        lifetime.When(l => l.StopApplication()).Do(_ => timeline.Record("stop application"));
        workerStop = new WorkerStop(
            lifetime,
            timeline.Clock,
            Options.Create(new WorkerSettings { WorkLeaseSeconds = 40, WorkCancelGraceSeconds = 14 }),
            code =>
            {
                exits.Add(code);
                timeline.Record("exit");
            });
    }

    public async ValueTask DisposeAsync()
    {
        workerStop.Dispose();
        await timeline.DisposeAsync();
        host.Dispose();
    }

    [Fact]
    public void NothingGivenUp_ExitsZeroAndCancelsNothing()
    {
        workerStop.GivenUp.Should().BeNull();
        workerStop.ExitCode.Should().Be(0);
        lifetime.DidNotReceive().StopApplication();
    }

    [Fact]
    public async Task GiveUp_EndsTheProcessWithItsExitCodeAtTheDeadlineAsync()
    {
        workerStop.GiveUp(Item);
        await timeline.ExpectAsync(new TimerArmed(Deadline), new Called("stop application"));

        timeline.Clock.Advance(Deadline - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await timeline.ExpectAsync(new TimerFired(Deadline), new Called("exit"));
        exits.Should().Equal(1);
    }

    [Fact]
    public async Task GiveUp_ASecondItem_KeepsTheFirstAndItsDeadlineAsync()
    {
        var other = Guid.Parse("33333333-3333-3333-3333-333333333333");
        workerStop.GiveUp(Item);
        await timeline.ExpectAsync(new TimerArmed(Deadline), new Called("stop application"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        workerStop.GiveUp(other);

        timeline.Unread.Should().BeEmpty();
        workerStop.GivenUp.Should().Be(Item);
        timeline.Clock.Advance(Deadline - TimeSpan.FromSeconds(1));
        await timeline.ExpectAsync(new TimerFired(Deadline), new Called("exit"));
    }

    [Fact]
    public async Task Dispose_ReleasesWhatAGiveUpCancelsAsync()
    {
        using var disposed = new WorkerStop(lifetime, timeline.Clock, Options.Create(new WorkerSettings()), _ => { });

        disposed.Dispose();

        await disposed.Invoking(s => s.RunUntilStoppedAsync(WorkAsync, Interval, CancellationToken.None))
            .Should().ThrowAsync<ObjectDisposedException>();
    }

    // ==========================================================================
    // Recurring work
    // ==========================================================================

    private Task WorkAsync(CancellationToken stopping)
    {
        timeline.Record("work");
        return Task.CompletedTask;
    }

    [Fact]
    public async Task RunUntilStopped_RunsAtOnceAndEachIntervalUntilTheHostStopsThenEndsCancelledAsync()
    {
        timeline.Watch(workerStop.RunUntilStoppedAsync(WorkAsync, Interval, host.Token), host.CancelAsync);
        await timeline.ExpectAsync(new Called("work"), new TimerArmed(Interval));
        timeline.Clock.Advance(Interval);
        await timeline.ExpectAsync(new TimerFired(Interval), new Called("work"), new TimerArmed(Interval));

        await host.CancelAsync();

        await timeline.ExpectAsync(new Finished(TaskStatus.Canceled));
    }

    [Fact]
    public async Task GiveUp_ArmsTheDeadlineAtHalfTheMarginThenStopsTheHostThenEndsTheWorkWithTheItemKnownAsync()
    {
        timeline.Watch(workerStop.RunUntilStoppedAsync(
            stopping =>
            {
                stopping.Register(() => timeline.Record($"given up {workerStop.GivenUp}"));
                return WorkAsync(stopping);
            },
            Interval,
            CancellationToken.None));
        await timeline.ExpectAsync(new Called("work"), new TimerArmed(Interval));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(
            new TimerArmed(Deadline), new Called("stop application"), new Called($"given up {Item}"), new Finished(TaskStatus.RanToCompletion));
        workerStop.GivenUp.Should().Be(Item);
        workerStop.ExitCode.Should().Be(1);
        exits.Should().BeEmpty();
    }

    [Fact]
    public Task GiveUp_StopsTheHostWithTheItemKnownAsync()
    {
        lifetime.When(l => l.StopApplication()).Do(_ => timeline.Record($"host stopped, {workerStop.GivenUp} given up"));

        workerStop.GiveUp(Item);

        return timeline.ExpectAsync(new TimerArmed(Deadline), new Called("stop application"), new Called($"host stopped, {Item} given up"));
    }

    [Fact]
    public async Task RunUntilStopped_AFailureOnceAnItemIsGivenUp_RunsToCompletionAsync()
    {
        timeline.Watch(workerStop.RunUntilStoppedAsync(
            async stopping =>
            {
                timeline.Record("work");
                await Task.Delay(Timeout.InfiniteTimeSpan, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw new InvalidOperationException("stopping failed");
            },
            Interval,
            CancellationToken.None));
        await timeline.ExpectAsync(new Called("work"));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(new TimerArmed(Deadline), new Called("stop application"), new Finished(TaskStatus.RanToCompletion));
    }

    [Fact]
    public async Task RunUntilStopped_AFailureWhileRunning_EndsWithItAsync()
    {
        var running = workerStop.RunUntilStoppedAsync(
            _ => throw new InvalidOperationException("db down"), Interval, CancellationToken.None);

        await running.Invoking(r => r.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("db down");
    }
}
