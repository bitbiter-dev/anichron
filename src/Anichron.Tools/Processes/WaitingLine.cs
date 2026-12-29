using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>A run ahead of a waiting one.</summary>
/// <param name="ProcessId">Its process.</param>
/// <param name="Command">Its command.</param>
/// <param name="Turn">What it said about itself, or <c>null</c> for a caller from an older worktree.</param>
internal sealed record RunAhead(int ProcessId, string Command, Turn? Turn)
{
    /// <summary>Whether it surely waits: only a run that says its work's time says so for certain.</summary>
    public bool Waits => Turn is { Started: false, Since: not null };
}

/// <summary>What a waiting run says about its place.</summary>
internal static class WaitingLine
{
    /// <summary>How the line starts.</summary>
    /// <param name="lockName">The lock.</param>
    public static string Start(string lockName) => $"waiting for the {lockName} lock";

    /// <summary>The line that ends a wait.</summary>
    /// <param name="lockName">The lock.</param>
    public static string End(string lockName) => $"took the {lockName} lock";

    /// <summary>The line: its place, the first holder, or the run that keeps the slot, how many labelled runs are ahead, and why others overtook it.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="own">The waiting run.</param>
    /// <param name="ahead">Those before it, holders first.</param>
    /// <param name="kept">The runs between two steps that keep a slot before it.</param>
    /// <param name="zone">Where the reader is.</param>
    public static string Of(MachineLock machineLock, Turn own, IReadOnlyList<RunAhead> ahead, IReadOnlyList<Turn> kept, TimeZoneInfo zone)
    {
        var turns = ahead.Select(run => run.Turn).OfType<Turn>().ToList();
        var labelled = turns.Concat(kept).Count(turn => turn.Labelled);
        var waiting = ahead.Skip(machineLock.Slots).Select(run => run.Turn).OfType<Turn>().Where(turn => turn is { Kind: TurnKind.Sweep, Started: false });
        var later = turns.Where(turn => turn.Arrived > own.Arrived).ToList();
        var overtook = later.Union(waiting).Count(turn => turn.Labelled == own.Labelled && turn.WorkSince == own.WorkSince && turn.Kind != own.Kind);
        var earlierWork = later.Exists(turn => turn.Labelled == own.Labelled && turn.WorkSince < own.WorkSince);
        var by = kept.Count > 0 && ahead.Count(run => !run.Waits) < machineLock.Slots
            ? $"kept between two steps of process {Number(Ticket.IdOf(kept[0].Owner))} in {kept[0].Directory}"
            : $"held by process {Number(ahead[0].ProcessId)}: {ahead[0].Command}";
        var place = $"{Start(machineLock.Name)}, behind {Number(ahead.Count + kept.Count)}, {by}";
        return string.Join(
            "; ", ((string?[])[place, Labelled(labelled), earlierWork ? "work that started earlier goes first" : null, Overtaken(own, overtook, zone)]).OfType<string>());
    }

    private static string? Labelled(int count) => count == 0 ? null : $"with {SkipsQueueLabel.Name} ahead: {Number(count)}";

    private static string? Overtaken(Turn own, int count, TimeZoneInfo zone) => (count, own.Kind) switch
    {
        (0, _) => null,
        (_, TurnKind.Sweep) =>
            $"short runs that went ahead: {Number(count)}, none will from {TimeZoneInfo.ConvertTime(own.OvertakenUntil, zone).ToString("HH:mm", CultureInfo.InvariantCulture)}",
        _ => $"a sweep that has waited {Number((int)TurnOrder.SweepLimit.TotalMinutes)} minutes goes first",
    };

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}
