using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Slots;

/// <summary>A lock on the board.</summary>
/// <param name="Lock">The lock.</param>
/// <param name="Runs">Its runs, first to last.</param>
internal sealed record LockState(MachineLock Lock, IReadOnlyList<QueuedRun> Runs)
{
    /// <summary>What else is known of the lock, in parts (<see cref="RunnerStatus"/>).</summary>
    public IReadOnlyList<string> Status { get; init; } = [];

    /// <summary>
    /// The lock with its runs in the order they are served: those that hold a slot, then those that wait, in the order of
    /// <see cref="TurnOrder"/>, then those that say nothing about themselves. For the queue of the clone's own runner,
    /// whose tickets stay in arrival order.
    /// </summary>
    /// <param name="now">The time.</param>
    public LockState AsServed(DateTimeOffset now)
    {
        List<Turn> order = [.. TurnOrder.Sort(Runs.Select(run => run.Turn).OfType<Turn>(), now)];
        return this with { Runs = [.. Runs.OrderBy(run => !run.Holds).ThenBy(run => run.Turn is { } turn ? order.IndexOf(turn) : order.Count)] };
    }
}

/// <summary>What holds each lock and what waits for it, a row for each run.</summary>
internal static partial class SlotsBoard
{
    /// <summary>The most characters a command or step takes.</summary>
    private const int widest = 60;

    /// <summary>The board's rows: each lock, its runs under it, and a blank one between two locks.</summary>
    /// <param name="locks">The locks, in order.</param>
    /// <param name="now">The time.</param>
    /// <param name="ink">Colours it.</param>
    public static IEnumerable<Row> Of(IReadOnlyList<LockState> locks, DateTimeOffset now, Ink ink)
    {
        var runs = locks.SelectMany(state => state.Runs).ToList();
        var command = runs.Select(run => StepOrCommand(run).Length).DefaultIfEmpty().Max();
        var worktree = runs.Select(run => Worktree(run).Length).DefaultIfEmpty().Max();
        return locks.SelectMany((state, index) => (IEnumerable<Row>)[
            .. Enumerable.Repeat(Row.Blank, Math.Min(index, 1)),
            new Row($"{ink.Strong(state.Lock.Name.ToUpperInvariant())}  ", Counts(state)),
            .. state.Runs.Select(run => new Row(
                $"  {Mark(run, ink)} ",
                string.Join("  ", StepOrCommand(run).PadRight(command), Worktree(run).PadRight(worktree), Since(run, now), Label(run)).TrimEnd())),
        ]);
    }

    private static string Counts(LockState state)
    {
        var held = state.Runs.Count(run => run.Holds);
        var kept = state.Runs.Count(run => run.Kept);
        var counts = $"{held} of {state.Lock.Slots} in use, {(kept == 0 ? "" : $"{kept} kept, ")}{state.Runs.Count - held - kept} waiting";
        return string.Join(", ", [counts, .. state.Status]);
    }

    private static string Mark(QueuedRun run, Ink ink) => run switch
    {
        { Holds: true } => ink.Good("●"),
        { Kept: true } => ink.Dim("◌"),
        _ => ink.Dim("○"),
    };

    /// <summary>The step a run is at, or else the start of its command, without the directories of its script and its landing.</summary>
    /// <param name="run">The run.</param>
    private static string StepOrCommand(QueuedRun run)
    {
        if (run.Kept)
            return "kept between two steps";
        var what = run.Turn?.Step ?? Directories().Replace(run.Command, "");
        return what.Length > widest ? $"{what[..(widest - 1)]}…" : what;
    }

    /// <summary>The worktree a run was started in, or that its command names, or else its directory.</summary>
    /// <param name="run">The run.</param>
    private static string Worktree(QueuedRun run)
        => WorktreeName().Match(run.Turn?.Directory ?? run.Command) is { Success: true } name ? name.Groups[1].Value : run.Turn?.Directory ?? "";

    private static string Since(QueuedRun run, DateTimeOffset now) => run switch
    {
        { Kept: true } => "",
        { Holds: false, Turn: { } turn } => $"waiting {Time(now - turn.Arrived)}",
        { Turn.StartedAt: { } started } => $"for {Time(now - started)}",
        { Turn: { } turn } => $"arrived {Time(now - turn.Arrived)} ago",
        _ => "",
    };

    private static string Label(QueuedRun run) => run.Turn is { Labelled: true } ? SkipsQueueLabel.Name : "";

    private static string Time(TimeSpan time)
        => time < TimeSpan.FromHours(1) ? $"{time.Minutes}m {time.Seconds:00}s" : $"{(int)time.TotalHours}h {time.Minutes:00}m";

    [GeneratedRegex("^/[^ ]*/| in /.*$")]
    private static partial Regex Directories();

    [GeneratedRegex(@"/\.claude/worktrees/([^/]+)")]
    private static partial Regex WorktreeName();
}
