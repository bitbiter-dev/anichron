using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>A run ahead of a waiting one.</summary>
/// <param name="ProcessId">Its process.</param>
/// <param name="Turn">What it said about itself, or <c>null</c> for a caller from an older worktree.</param>
internal sealed record RunAhead(int ProcessId, Turn? Turn);

/// <summary>What a waiting run says about its place.</summary>
internal static class WaitingLine
{
    /// <summary>How the line starts.</summary>
    /// <param name="lockName">The lock.</param>
    public static string Start(string lockName) => $"waiting for the {lockName} lock";

    /// <summary>The line that ends a wait.</summary>
    /// <param name="lockName">The lock.</param>
    public static string End(string lockName) => $"took the {lockName} lock";

    /// <summary>The line: its place, the first holder, how many labelled runs are ahead, and why others overtook it.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="own">The waiting run.</param>
    /// <param name="ahead">Those before it, holders first.</param>
    /// <param name="holding">The first one's command.</param>
    /// <param name="zone">Where the reader is.</param>
    public static string Of(MachineLock machineLock, Turn own, IReadOnlyList<RunAhead> ahead, string holding, TimeZoneInfo zone)
    {
        var turns = ahead.Select(run => run.Turn).OfType<Turn>().ToList();
        var labelled = turns.Count(turn => turn.Labelled);
        var waiting = ahead.Skip(machineLock.Slots).Select(run => run.Turn).OfType<Turn>().Where(turn => turn is { Kind: TurnKind.Sweep, Started: false });
        var overtook = turns.Where(turn => turn.Arrived > own.Arrived).Union(waiting).Count(turn => turn.Labelled == own.Labelled && turn.Kind != own.Kind);
        var place = $"{Start(machineLock.Name)}, behind {Number(ahead.Count)}, held by process {Number(ahead[0].ProcessId)}: {holding}";
        return string.Join("; ", ((string?[])[place, Labelled(labelled), Overtaken(own, overtook, zone)]).OfType<string>());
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
