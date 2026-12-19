using System.Text.Json.Nodes;

namespace Anichron.Tools.Reports;

/// <summary>
/// Joins the reports of the per-project Stryker runs (ADR 0010) into one report of the same schema. Mutant ids are per
/// run, so each is prefixed with its report's position. A file in several reports comes from the one that tested any of
/// its mutants (Ignored and CompileError ones were not tested). Anything that would make the merged report claim more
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
        var versions = reports.Select(report => report.Json["schemaVersion"]?.ToString() ?? "").Distinct().Order(StringComparer.Ordinal).ToList();
        if (versions.Count > 1)
            throw Refused($"schema versions differ: {string.Join(", ", versions)}");
        if (versions[0] != SchemaVersion)
            throw Refused($"unknown schema version {versions[0]}; merge knows version {SchemaVersion}");
        if (reports.Any(report => !JsonNode.DeepEquals(report.Json["thresholds"], reports[0].Json["thresholds"])))
            throw Refused("thresholds differ between the reports");

        var groups = reports
            .SelectMany((report, index) => report.Files.Select(file => (Path: file.Key, File: Numbered(file.Value!, index + 1))))
            .GroupBy(file => file.Path)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();
        var shared = groups.Where(group => group.Count(file => Tested(file.File)) > 1).Select(group => group.Key).ToList();
        if (shared.Count > 0)
            throw Refused($"{string.Join(", ", shared)} is tested in more than one report");

        var testFiles = reports.SelectMany(report => report.Json["testFiles"] as JsonObject ?? []).ToList();
        var renamed = testFiles.SelectMany(file => Tests(file.Value))
            .GroupBy(test => test["id"]!.ToString())
            .Where(group => group.Select(test => test["name"]?.ToJsonString()).Distinct().Count() > 1)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (renamed.Count > 0)
            throw Refused($"test id {string.Join(", ", renamed)} has more than one name");

        return new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["thresholds"] = reports[0].Json["thresholds"]?.DeepClone(),
            ["projectRoot"] = CommonRoot(reports.Select(report => report.Json["projectRoot"]?.ToString() ?? "")),
            ["files"] = new JsonObject(groups.Select(group => KeyValuePair.Create(
                group.Key, (JsonNode?)group.Select(file => file.File).OrderBy(file => Tested(file) ? 0 : 1).First()))),
            ["testFiles"] = new JsonObject(testFiles
                .GroupBy(file => file.Key)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => KeyValuePair.Create(group.Key, (JsonNode?)JoinedTests(group.Select(file => file.Value!).ToList())))),
        };
    }

    private static JsonNode Numbered(JsonNode file, int position)
    {
        var numbered = file.DeepClone();
        foreach (var mutant in StrykerReport.Mutants(numbered))
            mutant["id"] = $"{position}.{mutant["id"]}";
        return numbered;
    }

    private static bool Tested(JsonNode file) => StrykerReport.Mutants(file).Any(mutant => StrykerReport.Status(mutant) is not ("Ignored" or "CompileError"));

    private static IEnumerable<JsonNode> Tests(JsonNode? file) => (file?["tests"] as JsonArray ?? []).Select(test => test!);

    private static JsonNode JoinedTests(IReadOnlyList<JsonNode> files)
    {
        var joined = files[0].DeepClone();
        joined["tests"] = new JsonArray([.. files.SelectMany(Tests)
            .GroupBy(test => test["id"]!.ToString())
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.First().DeepClone())]);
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

    private static ToolStopException Refused(string reason) => new($"merge refused: {reason}");
}
