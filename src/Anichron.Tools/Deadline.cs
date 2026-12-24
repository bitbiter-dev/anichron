namespace Anichron.Tools;

/// <summary>
/// The end of waits that poll, a timeout from its start. Time asleep or with <c>gh</c> failing does not count: a look
/// later than the poll plus <see cref="Slack"/> after the previous one moves the end on by the excess.
/// </summary>
internal sealed class Deadline
{
    private readonly TimeProvider clock;
    private readonly TimeSpan poll;
    private DateTimeOffset last;
    private DateTimeOffset end;

    /// <summary>Starts it now.</summary>
    /// <param name="clock">Every clock read and wait.</param>
    /// <param name="poll">Between looks.</param>
    /// <param name="timeout">How long the waits may take together.</param>
    public Deadline(TimeProvider clock, TimeSpan poll, TimeSpan timeout)
    {
        this.clock = clock;
        this.poll = poll;
        last = clock.GetUtcNow();
        end = last + timeout;
    }

    internal static TimeSpan Slack => TimeSpan.FromSeconds(120);

    /// <summary>Polls until <paramref name="look"/> ends, or gives what <paramref name="timedOut"/> does at the end.</summary>
    /// <typeparam name="T">What the wait gives.</typeparam>
    /// <param name="look">One look.</param>
    /// <param name="timedOut">What the wait gives when it times out.</param>
    /// <param name="ct">A signal.</param>
    public async Task<T> PollAsync<T>(Func<Task<Polled<T>>> look, Func<Task<T>> timedOut, CancellationToken ct)
    {
        while (true)
        {
            var polled = await look();
            if (polled.Ended)
                return polled.Value;
            if (await TimedOutAsync(ct))
                return await timedOut();
        }
    }

    private async Task<bool> TimedOutAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        end += TimeSpan.FromTicks(Math.Max((now - last - poll - Slack).Ticks, 0));
        last = now;
        if (last >= end)
            return true;
        await Task.Delay(poll, clock, ct);
        return false;
    }
}

/// <summary>One look of a wait: <see cref="Value"/> once it has ended.</summary>
/// <typeparam name="T">What the wait gives.</typeparam>
/// <param name="Ended">Whether the wait is over.</param>
/// <param name="Value">What it gives.</param>
internal readonly record struct Polled<T>(bool Ended, T Value);

/// <summary>Makes a <see cref="Polled{T}"/>.</summary>
internal static class Polled
{
    public static Polled<T> Ended<T>(T value) => new(true, value);

    public static Polled<T> Pending<T>() => new(false, default!);
}
