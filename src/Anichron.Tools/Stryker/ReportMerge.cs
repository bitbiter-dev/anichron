using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

/// <summary>
/// Joins the reports of the per-project Stryker runs (ADR 0010) into one report of the same schema. Each mutant id is
/// prefixed with its report's position. A file in several reports comes from the one that tested any of its mutants
/// (<see cref="Tally.IsUntested"/>). Anything that would make the merged report claim more
/// than its parts do is refused.
/// </summary>
internal static class ReportMerge
{
    /// <summary>The one schema version the merge knows.</summary>
    public const string SchemaVersion = "2";

    /// <summary>Merges <paramref name="reports"/>, in order.</summary>
    /// <param name="reports">The reports.</param>
    /// <exception cref="ToolStopException">The merge is refused.</exception>
    public static JsonObject Merge(IReadOnlyList<StrykerReport> reports)
    {
        ReportJoin.Check([.. reports.Select(report => report.Json)], SchemaVersion);

        var groups = reports
            .SelectMany((report, index) => report.Files.Select(file => (Path: file.Key, File: ReportJoin.Renumbered(file.Value!, id => $"{index + 1}.{id}"))))
            .GroupBy(file => file.Path)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();
        var shared = groups.Where(group => group.Count(file => Tested(file.File)) > 1).Select(group => group.Key).ToList();
        if (shared.Count > 0)
            throw ReportJoin.Refused($"{string.Join(", ", shared)} is tested in more than one report");

        var testFiles = reports.SelectMany(report => report.Json["testFiles"] as JsonObject ?? []).ToList();
        var renamed = testFiles.SelectMany(file => Tests(file.Value))
            .GroupBy(test => test["id"]!.ToString())
            .Where(group => group.Select(test => test["name"]?.ToJsonString()).Distinct().Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (renamed.Count > 0)
            throw ReportJoin.Refused($"test id {string.Join(", ", renamed)} has more than one name");

        return new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["thresholds"] = reports[0].Json["thresholds"]?.DeepClone(),
            ["projectRoot"] = CommonRoot(reports.Select(report => report.Json["projectRoot"]?.ToString() ?? "")),
            ["files"] = new JsonObject(groups.Select(group => KeyValuePair.Create(
                group.Key, group.Select(file => file.File).MinBy(file => Tested(file) ? 0 : 1)))),
            ["testFiles"] = new JsonObject(testFiles
                .GroupBy(file => file.Key)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => KeyValuePair.Create(group.Key, (JsonNode?)JoinedTests(group.Select(file => file.Value!).ToList())))),
        };
    }

    private static bool Tested(JsonNode file) => StrykerReport.Mutants(file).Any(mutant => !Tally.IsUntested(StrykerReport.Status(mutant)));

    private static IEnumerable<JsonNode> Tests(JsonNode? file) => (file?["tests"] as JsonArray ?? []).Select(test => test!);

    private static JsonNode JoinedTests(IReadOnlyList<JsonNode> files)
    {
        var joined = files[0].DeepClone();
        joined["tests"] = new JsonArray([.. files.SelectMany(Tests)
            .DistinctBy(test => test["id"]!.ToString())
            .OrderBy(test => test["id"]!.ToString(), StringComparer.Ordinal)
            .Select(test => test.DeepClone())]);
        return joined;
    }

    /// <summary>The deepest folder every one of <paramref name="roots"/> is in.</summary>
    /// <param name="roots">The reports' project roots.</param>
    private static string CommonRoot(IEnumerable<string> roots)
    {
        var parts = roots.Select(root => root.Split('/')).ToList();
        var depth = 0;
        while (parts.TrueForAll(root => root.Length > depth && root[depth] == parts[0][depth]))
            depth++;
        return string.Join('/', parts[0].Take(depth));
    }
}
