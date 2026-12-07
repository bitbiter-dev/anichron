namespace Anichron.Core.Work;

/// <summary>What the queue holds for one schedule key.</summary>
/// <param name="LastFinishedAt">The latest finish of an item with the key, whatever its outcome; null when none finished.</param>
/// <param name="ActiveItemId">An item with the key that is queued or running, a running one first; null when none is.</param>
public sealed record ScheduleRun(Instant? LastFinishedAt, Guid? ActiveItemId)
{
    public static ScheduleRun Never { get; } = new(null, null);
}

public enum ScheduleState
{
    /// <summary>Its next run lies ahead.</summary>
    Upcoming = 1,

    /// <summary>The scheduler enqueues it at its next tick.</summary>
    Due = 2,

    /// <summary>An item with its key is queued or running.</summary>
    Active = 3,
}

/// <summary>When a schedule runs next.</summary>
/// <param name="NextAt">The last finish plus the interval; null when it never finished.</param>
/// <param name="State">Whether it waits, is due or is active.</param>
/// <param name="ActiveItemId">The queued or running item, when <see cref="ScheduleState.Active"/>.</param>
public sealed record ScheduleTime(Instant? NextAt, ScheduleState State, Guid? ActiveItemId);

/// <summary>The due rule, shared by the Worker's scheduler and the admin's view of it.</summary>
public static class ScheduleTiming
{
    /// <summary>
    /// Active while an item with the key is queued or running; otherwise due once it never finished or its last
    /// finish is at least an interval ago.
    /// </summary>
    /// <param name="run">What the queue holds for the key.</param>
    /// <param name="interval">The kind's interval.</param>
    /// <param name="now">The instant compared with.</param>
    public static ScheduleTime Of(ScheduleRun run, Duration interval, Instant now)
    {
        var next = run.LastFinishedAt + interval;
        if (run.ActiveItemId is { } active)
            return new ScheduleTime(next, ScheduleState.Active, active);
        return new ScheduleTime(next, next > now ? ScheduleState.Upcoming : ScheduleState.Due, null);
    }
}
