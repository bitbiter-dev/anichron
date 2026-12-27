using Anichron.Tools.Stryker.Runs;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.UiMutation;

/// <summary>What a StrykerJS run logs.</summary>
internal static partial class StrykerLog
{
    private const string failedTests = "One or more tests failed in the initial test run:";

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

    /// <summary>Why the run's initial test run failed, colours ignored; <c>null</c> when it logged no such failure.</summary>
    /// <param name="log">The run's output.</param>
    /// <param name="seed">The seed its tests were shuffled with.</param>
    public static InitialRunFailure? FailureOfInitialRun(string log, int seed)
    {
        var plain = Colours().Replace(log, "");
        if (plain.IndexOf(failedTests, StringComparison.Ordinal) is var failed and >= 0)
            return new InitialRunFailure(InitialRunFailure.FailedTests, [.. FailedTest().Matches(plain[failed..]).Select(test => test.Groups["name"].Value)], seed);
        if (plain.Contains("Initial test run timed out!", StringComparison.Ordinal))
            return new InitialRunFailure(InitialRunFailure.TimeLimit, [], seed);
        return plain.Contains("One or more tests resulted in an error:", StringComparison.Ordinal)
            ? new InitialRunFailure(InitialRunFailure.ErrorOutsideATest, [], seed)
            : null;
    }

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\e\[[0-9;]*m")]
    private static partial Regex Colours();

    /// <summary>A failed test's name, on a line indented once above its message, indented twice.</summary>
    [GeneratedRegex(@"^\t(?<name>[^\t\n]+)\n\t\t", RegexOptions.Multiline)]
    private static partial Regex FailedTest();

    [GeneratedRegex(@"(?<reused>\d+) of (?<all>\d+) mutant result\(s\) are reused")]
    private static partial Regex Reused();
}
