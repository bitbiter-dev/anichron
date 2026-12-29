using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Slots;

/// <summary>A lock on the board.</summary>
/// <param name="Lock">The lock.</param>
/// <param name="Runs">Its runs, first to last.</param>
internal sealed record LockState(MachineLock Lock, IReadOnlyList<QueuedRun> Runs)
{
    /// <summary>The slots of the clone's own runner and its runs, counted with the lock's; <c>null</c> without one.</summary>
    public LockState? Remote { get; init; }

    public int Slots => Lock.Slots + (Remote?.Slots ?? 0);

    /// <summary>The runs on the board, each with where it runs or can: those that hold a slot, then those that wait, the runner's in the order it serves them.</summary>
    /// <param name="now">The time.</param>
    public IReadOnlyList<(QueuedRun Run, string Where)> Rows(DateTimeOffset now)
        => Remote is null
            ? [.. Runs.Select(run => (run, ""))]
            : [.. Runs.Select(run => (Run: run, Where: "this machine")).Concat(InOrder(Remote.Runs, now).Select(run => (Run: run, Where: run.Holds ? "remote" : "either"))).OrderBy(row => !row.Run.Holds)];

    /// <summary><paramref name="runs"/> in the order of <see cref="TurnOrder"/>, then those that say nothing about themselves.</summary>
    /// <param name="runs">The runs.</param>
    /// <param name="now">The time.</param>
    private static IEnumerable<QueuedRun> InOrder(IReadOnlyList<QueuedRun> runs, DateTimeOffset now)
    {
        List<Turn> order = [.. TurnOrder.Sort(runs.Select(run => run.Turn).OfType<Turn>(), now)];
        return runs.OrderBy(run => run.Turn is { } turn ? order.IndexOf(turn) : order.Count);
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
        var runs = locks.SelectMany(state => state.Rows(now)).Select(row => row.Run).ToList();
        var command = runs.Select(run => StepOrCommand(run).Length).DefaultIfEmpty().Max();
        var worktree = runs.Select(run => Worktree(run).Length).DefaultIfEmpty().Max();
        return locks.SelectMany((state, index) => (IEnumerable<Row>)[
            .. Enumerable.Repeat(Row.Blank, Math.Min(index, 1)),
            new Row($"{ink.Strong(state.Lock.Name.ToUpperInvariant())}  ", Counts(state, now)),
            .. state.Rows(now).Select(row => new Row(
                row.Run.Holds ? $"  {ink.Good("●")} " : $"  {ink.Dim("○")} ",
                string.Join("  ", [StepOrCommand(row.Run).PadRight(command), Worktree(row.Run).PadRight(worktree), .. Notes(row.Run, row.Where, now)]).TrimEnd())),
        ]);
    }

    private static string Counts(LockState state, DateTimeOffset now)
    {
        var rows = state.Rows(now);
        var held = rows.Count(row => row.Run.Holds);
        return $"{held} of {state.Slots} in use, {rows.Count - held} waiting";
    }

    /// <summary>The step a run is at, or else the start of its command, without the directories of its script and its landing.</summary>
    /// <param name="run">The run.</param>
    private static string StepOrCommand(QueuedRun run)
    {
        var what = run.Turn?.Step ?? Directories().Replace(run.Command, "");
        return what.Length > widest ? $"{what[..(widest - 1)]}…" : what;
    }

    /// <summary>The worktree a run was started in, or that its command names, or else its directory.</summary>
    /// <param name="run">The run.</param>
    private static string Worktree(QueuedRun run)
        => WorktreeName().Match(run.Turn?.Directory ?? run.Command) is { Success: true } name ? name.Groups[1].Value : run.Turn?.Directory ?? "";

    private static string Since(QueuedRun run, DateTimeOffset now) => run switch
    {
        { Holds: false, Turn: { } turn } => $"waiting {Time(now - turn.Arrived)}",
        { Turn.StartedAt: { } started } => $"for {Time(now - started)}",
        { Turn: { } turn } => $"arrived {Time(now - turn.Arrived)} ago",
        _ => "",
    };

    private static IEnumerable<string> Notes(QueuedRun run, string where, DateTimeOffset now)
        => new[] { Since(run, now), where, run.Turn is { Labelled: true } ? SkipsQueueLabel.Name : "" }.Where(note => note.Length > 0);

    private static string Time(TimeSpan time)
        => time < TimeSpan.FromHours(1) ? $"{time.Minutes}m {time.Seconds:00}s" : $"{(int)time.TotalHours}h {time.Minutes:00}m";

    [GeneratedRegex("^/[^ ]*/| in /.*$")]
    private static partial Regex Directories();

    [GeneratedRegex(@"/\.claude/worktrees/([^/]+)")]
    private static partial Regex WorktreeName();
}
