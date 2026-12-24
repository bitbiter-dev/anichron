using Anichron.Testing.Time;

namespace Anichron.Tools.Tests.Unit;

public sealed class DeadlineTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();

    private static TimeSpan Poll => TimeSpan.FromSeconds(30);

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private Task<string> WaitAsync(int timeoutSeconds, Func<int, Polled<string>> look)
    {
        var deadline = new Deadline(timeline.Clock, Poll, TimeSpan.FromSeconds(timeoutSeconds));
        var looks = 0;
        var wait = deadline.PollAsync(
            () =>
            {
                timeline.Record($"look {++looks}");
                return Task.FromResult(look(looks));
            },
            () => Task.FromResult("timed out"),
            timeline.Lifetime);
        timeline.Watch(wait);
        return wait;
    }

    [Fact]
    public async Task ALookThatEnds_GivesItsValueWithoutWaiting()
    {
        var wait = WaitAsync(60, _ => Polled.Ended("done"));

        await timeline.ExpectAsync(new Called("look 1"), new Finished(TaskStatus.RanToCompletion));
        (await wait).Should().Be("done");
    }

    [Fact]
    public async Task PendingLooks_PollUntilTheTimeout()
    {
        var wait = WaitAsync(60, _ => Polled.Pending<string>());

        await timeline.ExpectAsync(new Called("look 1"), new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("look 2"), new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("look 3"), new Finished(TaskStatus.RanToCompletion));
        (await wait).Should().Be("timed out");
    }

    [Fact]
    public async Task ALookThatEndsLater_GivesItsValue()
    {
        var wait = WaitAsync(60, looks => looks == 2 ? Polled.Ended("done") : Polled.Pending<string>());

        await timeline.ExpectAsync(new Called("look 1"), new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("look 2"), new Finished(TaskStatus.RanToCompletion));
        (await wait).Should().Be("done");
    }

    [Theory]
    [InlineData(150, false)]
    [InlineData(151, true)]
    public async Task ALongGap_UsesOnlyThePollAndTheSlackOfTheTimeout(int timeoutSeconds, bool goesOn)
    {
        var wait = WaitAsync(timeoutSeconds, looks =>
        {
            if (looks == 2)
                timeline.Clock.Advance(TimeSpan.FromSeconds(1000));
            return Polled.Pending<string>();
        });

        await timeline.ExpectAsync(new Called("look 1"), new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll), new Called("look 2"));
        if (goesOn)
        {
            await timeline.ExpectAsync(new TimerArmed(Poll));
            return;
        }

        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));
        (await wait).Should().Be("timed out");
    }
}
