namespace Anichron.Tools.Processes;

/// <summary>How long a run holds a machine lock.</summary>
internal enum TurnKind
{
    /// <summary>Minutes: goes ahead of a sweep of the same work that has not waited <see cref="TurnOrder.SweepLimit"/>.</summary>
    Short = 0,

    /// <summary>A whole project's mutation run.</summary>
    Sweep = 1,
}

/// <summary>What a run in a <see cref="LockQueue"/> says about itself.</summary>
/// <param name="Owner">Its process, as a ticket names it.</param>
/// <param name="Kind">How long it holds the lock.</param>
/// <param name="Arrived">When it joined the queue.</param>
/// <param name="Labelled">Whether its issue or PR has the label <see cref="SkipsQueueLabel.Name"/>.</param>
internal sealed record Turn(string Owner, TurnKind Kind, DateTimeOffset Arrived, bool Labelled)
{
    /// <summary>Whether it holds the lock. Its ticket is then its own until it ends, whatever number of slots others count.</summary>
    public bool Started { get; init; }

    /// <summary>When it took the lock; <c>null</c> while it waits, or for a run from an older worktree.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>Where it was started; <c>null</c> for a run from an older worktree.</summary>
    public string? Directory { get; init; }

    /// <summary>What it does now, when its work says so (<see cref="NoteStep"/>).</summary>
    public string? Step { get; init; }

    /// <summary>When its work began to use the queues (<see cref="WorkPlace"/>), or its arrival without a place, that of the whole run for a step (<see cref="StepOf"/>); <c>null</c> for a run from an older worktree.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>The process id of the run it is a step of (<see cref="LockQueue.ExpectAsync"/>), if any.</summary>
    public int? StepOf { get; init; }

    /// <summary>The time that orders its work among the others.</summary>
    public DateTimeOffset WorkSince => Since ?? Arrived;

    public DateTimeOffset OvertakenUntil => Arrived + TurnOrder.SweepLimit;
}

/// <summary>Says what a run that holds a lock does now, for whoever reads the queue; never fails the work.</summary>
/// <param name="step">What it does.</param>
internal delegate Task NoteStep(string step);

/// <summary>The order in which waiting runs are served.</summary>
internal static class TurnOrder
{
    /// <summary>The longest short runs overtake a sweep of their work.</summary>
    public static TimeSpan SweepLimit => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Labelled runs, then the others; within each, the work that started earlier; within one work, sweeps past
    /// <see cref="SweepLimit"/>, short runs, other sweeps, each by arrival.
    /// </summary>
    /// <param name="waiting">The waiting runs.</param>
    /// <param name="now">The time.</param>
    public static IReadOnlyList<Turn> Sort(IEnumerable<Turn> waiting, DateTimeOffset now)
        => [.. waiting.OrderByDescending(turn => turn.Labelled).ThenBy(turn => turn.WorkSince).ThenBy(turn => Rank(turn, now)).ThenBy(turn => turn.Arrived)];

    /// <summary>The runs of <paramref name="expecting"/> between two steps (<see cref="LockQueue.ExpectAsync"/>): no step of theirs is in the queue.</summary>
    /// <param name="queued">What the live runs in the queue say.</param>
    /// <param name="expecting">The live expecting runs.</param>
    public static IEnumerable<Turn> BetweenSteps(IEnumerable<Turn?> queued, IEnumerable<Turn> expecting)
    {
        var inStep = queued.Select(turn => turn?.StepOf).ToHashSet();
        return expecting.Where(run => !inStep.Contains(Ticket.IdOf(run.Owner)));
    }

    /// <summary>The time until a waiting run looks again: <paramref name="poll"/>, or less when its sweep's limit comes first.</summary>
    /// <param name="turn">The run.</param>
    /// <param name="poll">The time between looks.</param>
    /// <param name="now">The time.</param>
    public static TimeSpan NextLook(Turn turn, TimeSpan poll, DateTimeOffset now)
        => turn.Kind == TurnKind.Sweep
            ? new[] { poll, turn.OvertakenUntil - now }.Where(wait => wait > TimeSpan.Zero).Min()
            : poll;

    private static int Rank(Turn turn, DateTimeOffset now) => turn.Kind switch
    {
        TurnKind.Sweep when now >= turn.OvertakenUntil => 0,
        TurnKind.Short => 1,
        _ => 2,
    };
}
