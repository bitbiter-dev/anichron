using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>What came of one file's mutants in a step, those it left out not counted.</summary>
/// <param name="File">The file, relative to the checkout.</param>
/// <param name="Killed">How many a test killed.</param>
/// <param name="Survived">How many survived.</param>
/// <param name="Uncovered">How many no test covers.</param>
/// <param name="TimedOut">How many timed out.</param>
/// <param name="Errored">How many ended in an error.</param>
/// <param name="Tests">The tests that cover them, summed over the mutants.</param>
/// <param name="Seconds">How long their tests ran, summed over the mutants, or <c>null</c> when the report measures none.</param>
/// <param name="Pending">How many the run had not finished with.</param>
/// <param name="KillerSets">
/// Which tests its detected mutants depend on, or <c>null</c> for a UI run's file and for a record whose
/// <c>killerSets</c> left some sets out.
/// </param>
internal sealed record FileResult(
    string File, int Killed, int Survived, int Uncovered, int TimedOut, int Errored, int Tests, double? Seconds = null, int Pending = 0,
    [property: JsonPropertyName("distinctKillerSets")] KillerSets? KillerSets = null)
{
    [JsonIgnore]
    public int Tested => Killed + Survived + TimedOut + Errored;

    [JsonIgnore]
    public bool HasUndetected => Survived + Uncovered + Errored + Pending > 0;

    /// <summary>The files of <paramref name="report"/> with a mutant the step tested, found uncovered or left pending.</summary>
    /// <param name="report">The step's report.</param>
    /// <param name="name">A reported file's path from the checkout.</param>
    /// <param name="ran">Whether the step, not an earlier one, gave a mutant of a reported file its result.</param>
    /// <param name="killerSets">Reads a reported file's <see cref="KillerSets"/>, or <c>null</c> to read none.</param>
    public static IReadOnlyList<FileResult> Of(
        StrykerReport report, Func<string, string> name, Func<string, JsonNode, bool> ran, Func<JsonNode, KillerSets>? killerSets = null)
        => [.. report.Files
            .Select(file => Of(name(file.Key), StrykerReport.Mutants(file.Value).Where(mutant => ran(file.Key, mutant))) with { KillerSets = killerSets?.Invoke(file.Value!) })
            .Where(result => result.Tested + result.Uncovered + result.Pending > 0)];

    private static FileResult Of(string file, IEnumerable<JsonNode> mutants)
    {
        var counted = mutants
            .Select(mutant => (Status: StrykerReport.Status(mutant), Tests: mutant["coveredBy"]?.AsArray().Count ?? 0, Milliseconds: mutant["duration"]?.GetValue<double>()))
            .Where(mutant => Tally.IsValid(mutant.Status) || Tally.IsErrored(mutant.Status) || Tally.IsPending(mutant.Status))
            .ToList();
        var measured = counted.Select(mutant => mutant.Milliseconds).OfType<double>().ToList();
        return new FileResult(
            file, With("Killed"), With("Survived"), counted.Count(mutant => Tally.IsUncovered(mutant.Status)), With("Timeout"), counted.Count(mutant => Tally.IsErrored(mutant.Status)), counted.Sum(mutant => mutant.Tests),
            measured.Count == 0 ? null : Math.Round(measured.Sum() / 1000, 3), counted.Count(mutant => Tally.IsPending(mutant.Status)));

        int With(string status) => counted.Count(mutant => mutant.Status == status);
    }
}
