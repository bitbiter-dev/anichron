using Anichron.Tools.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// The mutants of a UI report no test is known to detect: survived, not covered, errored, or a
/// <see cref="WallClockTimeout"/>. They make a complete report a red baseline (<c>GLOSSARY.md</c>).
/// </summary>
internal static class Undetected
{
    /// <summary>Whether <paramref name="mutant"/> is one.</summary>
    /// <param name="mutant">A mutant's object.</param>
    public static bool Is(JsonNode mutant)
    {
        var status = StrykerReport.Status(mutant);
        return (Tally.IsValid(status) && !Tally.IsDetected(status)) || Tally.IsErrored(status) || WallClockTimeout.Is(mutant);
    }

    /// <summary>Those of <paramref name="report"/>.</summary>
    /// <param name="report">The report.</param>
    public static IReadOnlyList<ReportedMutant> In(StrykerReport report) => [.. report.AllMutants.Where(mutant => Is(mutant.Mutant))];

    /// <summary>A line for each of <paramref name="mutants"/>: its place, mutator and status.</summary>
    /// <param name="mutants">The mutants.</param>
    public static string Names(IEnumerable<ReportedMutant> mutants)
        => string.Join('\n', mutants.Select(mutant => $"  {mutant.Place} {mutant.Mutant["mutatorName"]}: {mutant.Status}"));

    /// <summary>Whether <paramref name="report"/> is complete, with no pending mutant, and holds an undetected one.</summary>
    /// <param name="report">The report.</param>
    public static bool IsRedBaseline(StrykerReport report)
        => !report.AllMutants.Any(mutant => Tally.IsPending(mutant.Status)) && In(report).Count > 0;
}
