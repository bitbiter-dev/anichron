using Anichron.Tools.Processes;
using System.Text;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>The phases of a step. A stack's own markers say which of them it has and when each starts.</summary>
internal static class PhaseNames
{
    public const string LockWait = "lock wait";
    public const string Start = "start";
    public const string Analysis = "analysis";
    public const string Build = "build";
    public const string Tests = "tests";
    public const string InitialRun = "initial test run";
    public const string Coverage = "coverage";
    public const string Mutants = "mutants";
}

/// <summary>What a command's output says about its phases.</summary>
/// <param name="First">The phase it starts in.</param>
/// <param name="Next">Each text whose line starts another phase, and that phase.</param>
internal sealed record PhaseMarkers(string First, IReadOnlyList<(string Text, string Phase)> Next);

/// <summary>Times the phases of the command whose output it is given, by when each marker's line ended.</summary>
/// <param name="clock">The time.</param>
/// <param name="markers">The command's markers; the heavy lock's are added.</param>
internal sealed class PhaseLog(TimeProvider clock, PhaseMarkers markers) : TextWriter
{
    private readonly IReadOnlyList<(string Text, string Phase)> next =
        [(HeavyLock.Waits, PhaseNames.LockWait), (HeavyLock.Taken, markers.First), .. markers.Next];

    private readonly OrderedDictionary<string, TimeSpan> spent = [];
    private readonly StringBuilder line = new();
    private string current = markers.First;
    private long since = clock.GetTimestamp();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value) => Write([value]);

    public override void Write(ReadOnlySpan<char> buffer)
    {
        var rest = buffer;
        while (rest.IndexOf('\n') is var end and >= 0)
        {
            line.Append(rest[..end]);
            EndLine();
            rest = rest[(end + 1)..];
        }

        line.Append(rest);
    }

    private void EndLine()
    {
        var text = line.ToString();
        line.Clear();
        foreach (var (_, phase) in next.Where(marker => text.Contains(marker.Text, StringComparison.Ordinal)))
            Enter(phase);
    }

    /// <summary>Ends the last phase, and returns the time of each in the order they started.</summary>
    public IReadOnlyList<Phase> End()
    {
        Enter(current);
        return [.. spent.Select(phase => new Phase(phase.Key, Math.Round(phase.Value.TotalSeconds, 1)))];
    }

    private void Enter(string phase)
    {
        var now = clock.GetTimestamp();
        spent[current] = spent.GetValueOrDefault(current) + clock.GetElapsedTime(since, now);
        (current, since) = (phase, now);
    }
}
