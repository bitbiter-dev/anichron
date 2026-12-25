using Anichron.Tools.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// A mutant's hinted killer, the test <c>stryker/killer-first.ts</c> runs alone before the rest of its covering set: the
/// mutant as StrykerJS hands it to the runner (its file relative to the UI, lines and columns from 0, its mutator and
/// replacement), and the killer as the runner names a test, <c>&lt;test file&gt;#&lt;full name&gt;</c>.
/// </summary>
/// <param name="File">The mutant's file, relative to the UI.</param>
/// <param name="StartLine">Its first line, from 0.</param>
/// <param name="StartColumn">Its first column, from 0.</param>
/// <param name="EndLine">Its last line, from 0.</param>
/// <param name="EndColumn">The column after it, from 0.</param>
/// <param name="MutatorName">Its mutator.</param>
/// <param name="Replacement">Its replacement.</param>
/// <param name="Killer">The test that killed it in the baseline, or empty for none.</param>
internal sealed record KillerHint(
    string File, int StartLine, int StartColumn, int EndLine, int EndColumn, string MutatorName, string Replacement, string Killer)
{
    /// <summary>The hint as the plugin reads it.</summary>
    public JsonObject ToJson() => new()
    {
        ["file"] = File,
        ["start"] = new JsonObject { ["line"] = StartLine, ["column"] = StartColumn },
        ["end"] = new JsonObject { ["line"] = EndLine, ["column"] = EndColumn },
        ["mutatorName"] = MutatorName,
        ["replacement"] = Replacement,
        ["killer"] = Killer,
    };

    /// <summary>Reads a hint <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The hint.</param>
    public static KillerHint FromJson(JsonNode json) => new(
        json["file"]!.GetValue<string>(),
        json["start"]!["line"]!.GetValue<int>(),
        json["start"]!["column"]!.GetValue<int>(),
        json["end"]!["line"]!.GetValue<int>(),
        json["end"]!["column"]!.GetValue<int>(),
        json["mutatorName"]!.GetValue<string>(),
        json["replacement"]!.GetValue<string>(),
        json["killer"]!.GetValue<string>());

    /// <summary>The mutant alone, whoever killed it.</summary>
    public (string File, int StartLine, int StartColumn, int EndLine, int EndColumn, string MutatorName, string Replacement) Mutant
        => (File, StartLine, StartColumn, EndLine, EndColumn, MutatorName, Replacement);
}

/// <summary>
/// The hinted killers of a run, written from the baseline it starts from into the file <c>stryker.config.json</c>'s
/// <c>killerFirst.hints</c> names (<c>docs/mutation-testing.md</c>, "The UI").
/// </summary>
internal static class KillerHints
{
    /// <summary>
    /// The hints of <paramref name="report"/>: each <c>Killed</c> mutant's first killer, when the report's test files
    /// name it.
    /// </summary>
    /// <param name="report">A StrykerJS report: lines and columns from 1, killers by report id.</param>
    public static IReadOnlyList<KillerHint> Of(JsonObject report)
        => [.. Mutants(report).Where(mutant => StrykerReport.Status(mutant.Json) == "Killed" && mutant.Hint.Killer.Length > 0).Select(mutant => mutant.Hint)];

    /// <summary>
    /// Writes the hints of <paramref name="baseline"/>'s report where <paramref name="paths"/>' config names, or deletes
    /// the file when there is no report.
    /// </summary>
    /// <param name="baseline">The baseline the run starts from.</param>
    /// <param name="paths">The checkout.</param>
    public static void Write(BaselineFiles baseline, UiPaths paths)
    {
        var file = FileIn(paths);
        if (baseline.Exists)
            File.WriteAllText(file, new JsonArray([.. Of(Report(baseline.Report)).Select(hint => hint.ToJson())]).ToJsonString());
        else if (File.Exists(file))
            File.Delete(file);
    }

    /// <summary>
    /// How many of the hinted mutants the run re-tested in the files <paramref name="owns"/> takes their hinted test
    /// killed alone (one test completed, the hint its killer); <c>null</c> when it re-tested none.
    /// </summary>
    /// <param name="report">The run's report.</param>
    /// <param name="paths">The checkout, whose hints file the run read.</param>
    /// <param name="owns">Whether the run owns a file's results.</param>
    public static string? Tally(string report, UiPaths paths, Func<string, bool> owns)
    {
        var file = FileIn(paths);
        IReadOnlyList<KillerHint> hints = File.Exists(file) ? [.. JsonNode.Parse(File.ReadAllText(file))!.AsArray().Select(hint => KillerHint.FromJson(hint!))] : [];
        var hinted = hints.Select(hint => hint.Mutant).ToHashSet();
        var ran = Mutants(Report(report))
            .Where(mutant => owns(mutant.Hint.File) && IsRetested(mutant.Json) && hinted.Contains(mutant.Hint.Mutant))
            .ToList();
        var killed = ran.Count(mutant => StrykerReport.Status(mutant.Json) == "Killed"
            && mutant.Json["testsCompleted"]?.GetValue<int>() == 1
            && hints.Contains(mutant.Hint));
        return ran.Count == 0 ? null : $"killed by their hinted test alone: {killed} of {ran.Count} hinted mutants";
    }

    /// <summary>
    /// Whether the run that wrote the report tested <paramref name="mutant"/>: only then has it a <c>duration</c>.
    /// StrykerJS gives a reused result none, and a result carried forward from another run's file keeps that run's.
    /// </summary>
    /// <param name="mutant">A mutant's object.</param>
    public static bool IsRetested(JsonNode mutant) => mutant["duration"] is not null;

    /// <summary>The hints file <paramref name="paths"/>' config names.</summary>
    /// <param name="paths">The checkout.</param>
    /// <exception cref="ToolStopException">The config names none.</exception>
    public static string FileIn(UiPaths paths)
        => JsonNode.Parse(File.ReadAllText(paths.Config))?["killerFirst"]?["hints"]?.GetValue<string>() is { } hints
            ? Path.Combine(paths.Ui, hints)
            : throw new ToolStopException($"{UiPaths.UiDirectory}/stryker.config.json names no killerFirst.hints");

    private static JsonObject Report(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    private static IEnumerable<(KillerHint Hint, JsonNode Json)> Mutants(JsonObject report)
    {
        var tests = (report["testFiles"]?.AsObject() ?? [])
            .SelectMany(file => file.Value!["tests"]!.AsArray().Select(test => (Id: test!["id"]!.GetValue<string>(), Name: $"{file.Key}#{test["name"]}")))
            .ToDictionary(test => test.Id, test => test.Name, StringComparer.Ordinal);
        return (report["files"]?.AsObject() ?? []).SelectMany(file => StrykerReport.Mutants(file.Value).Select(mutant =>
        {
            var killer = mutant["killedBy"]?.AsArray().FirstOrDefault()?.GetValue<string>() is { } id ? tests.GetValueOrDefault(id) : null;
            return (Hint(file.Key, mutant, killer ?? ""), mutant);
        }));
    }

    private static KillerHint Hint(string file, JsonNode mutant, string killer)
    {
        var location = mutant["location"]!;
        return new KillerHint(
            file,
            Position(location, "start", "line"),
            Position(location, "start", "column"),
            Position(location, "end", "line"),
            Position(location, "end", "column"),
            mutant["mutatorName"]!.GetValue<string>(),
            mutant["replacement"]?.GetValue<string>() ?? "",
            killer);
    }

    private static int Position(JsonNode location, string end, string axis) => location[end]![axis]!.GetValue<int>() - 1;
}
