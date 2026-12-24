using Microsoft.Extensions.Time.Testing;

namespace Anichron.Tools.Tests.Unit.Releasing;

/// <summary>A clock on which every wait is over at once, its time passed.</summary>
internal sealed class JumpingClock : FakeTimeProvider
{
    public List<TimeSpan> Waits { get; } = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Waits.Add(dueTime);
        Advance(dueTime);
        return timer;
    }
}
