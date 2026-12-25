using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

/// <summary>
/// What joining Stryker reports checks and renumbers, whichever runs wrote them: the backend's per-project reports
/// (<see cref="ReportMerge"/>), a run and its retest (<see cref="ReportRetest"/>) and a split UI run's shards
/// (<c>UiMutation/ShardMerge.cs</c>).
/// </summary>
internal static class ReportJoin
{
    /// <summary>
    /// Refuses <paramref name="reports"/> unless they all have the schema version <paramref name="known"/> and the
    /// same thresholds.
    /// </summary>
    /// <param name="reports">The reports.</param>
    /// <param name="known">The one schema version the caller knows.</param>
    /// <exception cref="ToolStopException">They are refused.</exception>
    public static void Check(IReadOnlyList<JsonObject> reports, string known)
    {
        var versions = reports.Select(report => report["schemaVersion"]?.ToString() ?? "").Distinct().Order(StringComparer.Ordinal).ToList();
        if (versions.Count > 1)
            throw Refused($"schema versions differ: {string.Join(", ", versions)}");
        if (versions[0] != known)
            throw Refused($"unknown schema version {versions[0]}; merge knows version {known}");
        if (reports.Any(report => !JsonNode.DeepEquals(report["thresholds"], reports[0]["thresholds"])))
            throw Refused("thresholds differ between the reports");
    }

    /// <summary>
    /// A copy of <paramref name="file"/> with each mutant's id from <paramref name="mutantId"/>, and each test its
    /// <c>killedBy</c> and <c>coveredBy</c> name from <paramref name="testId"/>, or kept with none.
    /// </summary>
    /// <param name="file">A report's file.</param>
    /// <param name="mutantId">A mutant's new id, from its id.</param>
    /// <param name="testId">A test's new id, from its id.</param>
    public static JsonNode Renumbered(JsonNode file, Func<string, string> mutantId, Func<string, string>? testId = null)
    {
        var renumbered = file.DeepClone();
        foreach (var mutant in StrykerReport.Mutants(renumbered))
        {
            mutant["id"] = mutantId(mutant["id"]!.ToString());
            foreach (var list in testId is null ? [] : new[] { "killedBy", "coveredBy" })
            {
                if (mutant[list] is JsonArray tests)
                    mutant[list] = new JsonArray([.. tests.Select(test => JsonValue.Create(testId!(test!.GetValue<string>())))]);
            }
        }

        return renumbered;
    }

    /// <summary>Each test file of <paramref name="report"/>: its path and its object.</summary>
    /// <param name="report">The report.</param>
    public static IEnumerable<KeyValuePair<string, JsonNode?>> TestFiles(StrykerReport report) => report.Json["testFiles"] as JsonObject ?? [];

    /// <summary>The tests of <paramref name="file"/>.</summary>
    /// <param name="file">A test file's object.</param>
    public static IEnumerable<JsonNode> Tests(JsonNode? file) => (file?["tests"] as JsonArray ?? []).Select(test => test!);

    /// <summary>Why the tests of <paramref name="reports"/> do not go together: the ids that name different tests, or <c>null</c>.</summary>
    /// <param name="reports">The reports.</param>
    public static string? TestIdConflict(IEnumerable<StrykerReport> reports)
    {
        var renamed = reports.SelectMany(TestFiles).SelectMany(file => Tests(file.Value))
            .GroupBy(test => test["id"]!.ToString())
            .Where(group => group.Select(test => test["name"]?.ToJsonString()).Distinct().Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        return renamed.Count > 0 ? $"test id {string.Join(", ", renamed)} has more than one name" : null;
    }

    /// <summary>A refused merge.</summary>
    /// <param name="reason">Why.</param>
    public static ToolStopException Refused(string reason) => new($"merge refused: {reason}");
}
