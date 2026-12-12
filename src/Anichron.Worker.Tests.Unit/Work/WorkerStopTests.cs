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

    private readonly Timeline timeline = new();
    private readonly IHostApplicationLifetime lifetime = Substitute.For<IHostApplicationLifetime>();
    private readonly List<int> exits = [];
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
    }

    [Fact]
    public void NothingGivenUp_ExitsZeroAndCancelsNothing()
    {
        workerStop.GivenUp.Should().BeNull();
        workerStop.ExitCode.Should().Be(0);
        workerStop.GivenUpToken.IsCancellationRequested.Should().BeFalse();
        workerStop.ExitDeadline.IsCancellationRequested.Should().BeFalse();
        lifetime.DidNotReceive().StopApplication();
    }

    [Fact]
    public async Task GiveUp_ArmsTheDeadlineAtHalfTheMarginThenAnnouncesTheItemAndStopsTheHostAsync()
    {
        workerStop.GivenUpToken.Register(() => timeline.Record($"given up {workerStop.GivenUp}"));

        workerStop.GiveUp(Item);

        await timeline.ExpectAsync(new TimerArmed(Deadline), new Called($"given up {Item}"), new Called("stop application"));
        workerStop.GivenUp.Should().Be(Item);
        workerStop.ExitCode.Should().Be(1);
        exits.Should().BeEmpty();
    }

    [Fact]
    public async Task GiveUp_EndsTheProcessWithItsExitCodeAtTheDeadlineThenCancelsTheDeadlineTokenAsync()
    {
        workerStop.ExitDeadline.Register(() => timeline.Record("deadline"));
        workerStop.GiveUp(Item);
        await timeline.ExpectAsync(new TimerArmed(Deadline), new Called("stop application"));

        timeline.Clock.Advance(Deadline - TimeSpan.FromTicks(1));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromTicks(1));

        await timeline.ExpectAsync(new TimerFired(Deadline), new Called("exit"), new Called("deadline"));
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
    public void Dispose_ReleasesBothTokens()
    {
        using var disposed = new WorkerStop(lifetime, timeline.Clock, Options.Create(new WorkerSettings()), _ => { });

        disposed.Dispose();

        disposed.Invoking(s => s.GivenUpToken).Should().Throw<ObjectDisposedException>();
        disposed.Invoking(s => s.ExitDeadline).Should().Throw<ObjectDisposedException>();
    }
}
