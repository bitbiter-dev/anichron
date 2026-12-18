using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>A file and the mutants a run is estimated to re-test in it.</summary>
/// <param name="Path">The file, relative to the UI.</param>
/// <param name="Estimate">The re-tests.</param>
internal sealed record FileEstimate(string Path, int Estimate);

/// <summary>Estimates a run's re-tests from the baseline it starts from.</summary>
internal static class Estimates
{
    /// <summary>
    /// Each candidate's mutants that a run re-tests: those on <paramref name="lines"/>, those a test of a test file in
    /// <paramref name="changed"/> covers or killed, and the static ones when any such test exists. Files with none are left out.
    /// </summary>
    /// <param name="baseline">The incremental report.</param>
    /// <param name="changed">The UI files changed since the baseline, relative to the UI.</param>
    /// <param name="candidates">The files to estimate, relative to the UI.</param>
    /// <param name="lines">Each candidate's changed lines of the baseline's source.</param>
    public static IReadOnlyList<FileEstimate> Of(
        JsonObject baseline,
        IReadOnlyCollection<string> changed,
        IEnumerable<string> candidates,
        IReadOnlyDictionary<string, IReadOnlyList<LineRange>> lines)
    {
        var touched = Touched(baseline, changed);
        var files = baseline["files"]!.AsObject();
        return
        [
            .. candidates
                .Select(path => new FileEstimate(path, Mutants(files[path]).Count(mutant =>
                    (touched.Count > 0 && mutant["static"]?.GetValue<bool>() == true)
                    || Tests(mutant).Any(touched.Contains)
                    || lines.GetValueOrDefault(path, []).Any(range => Within(mutant, range)))))
                .Where(file => file.Estimate > 0),
        ];
    }

    private static HashSet<string> Touched(JsonObject baseline, IReadOnlyCollection<string> changed)
        => [
            .. (baseline["testFiles"]?.AsObject() ?? [])
                .Where(file => changed.Contains(file.Key))
                .SelectMany(file => Array(file.Value?["tests"]))
                .Select(test => test!["id"]!.GetValue<string>()),
        ];

    private static IEnumerable<JsonNode> Mutants(JsonNode? file) => Array(file?["mutants"]).OfType<JsonNode>();

    private static IEnumerable<string> Tests(JsonNode mutant)
        => Array(mutant["coveredBy"]).Concat(Array(mutant["killedBy"])).Select(test => test!.GetValue<string>());

    private static bool Within(JsonNode mutant, LineRange range)
        => (mutant["location"]?["start"]?["line"]?.GetValue<int>() ?? 0) <= range.To
            && (mutant["location"]?["end"]?["line"]?.GetValue<int>() ?? int.MaxValue) >= range.From;

    private static JsonArray Array(JsonNode? node) => node as JsonArray ?? [];
}
