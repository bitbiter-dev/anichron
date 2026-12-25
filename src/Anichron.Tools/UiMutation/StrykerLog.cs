using Anichron.Tools.Stryker.Runs;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.UiMutation;

/// <summary>What a StrykerJS run logs.</summary>
internal static partial class StrykerLog
{
    public static PhaseMarkers Phases => new(
        PhaseNames.Start,
        [("Starting initial test run", PhaseNames.InitialRun), ("Initial test run succeeded", PhaseNames.Mutants)]);

    /// <summary>
    /// The mutants the run re-tested, from the last count its incremental differ logged
    /// (<c>Result: &lt;reused&gt; of &lt;all&gt; mutant result(s) are reused.</c>), colours ignored; <c>null</c> when it logged none.
    /// </summary>
    /// <param name="log">The run's output.</param>
    public static int? ReTests(string log)
        => Reused().Matches(Colours().Replace(log, "")) is { Count: > 0 } counts
            ? Number(counts[^1].Groups["all"]) - Number(counts[^1].Groups["reused"])
            : null;

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\e\[[0-9;]*m")]
    private static partial Regex Colours();

    [GeneratedRegex(@"(?<reused>\d+) of (?<all>\d+) mutant result\(s\) are reused")]
    private static partial Regex Reused();
}
