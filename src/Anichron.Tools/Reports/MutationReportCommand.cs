using Anichron.Tools.Processes;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Reports;

/// <summary>
/// The <c>mutation-report</c> tool: the backend's Stryker reports in CI (<c>scripts/tools.sh mutation-report</c>).
/// Every number it prints goes through <see cref="Tally.Of"/>, so a bad measurement is refused rather than scored.
/// </summary>
/// <param name="runner">Finds the checkout.</param>
/// <param name="workingDirectory">Where the tool was started.</param>
/// <param name="output">Its standard output.</param>
/// <param name="log">Its messages.</param>
internal sealed class MutationReportCommand(IProcessRunner runner, string workingDirectory, TextWriter output, TextWriter log)
{
    private const string usage =
        "usage: mutation-report tally <report> | summary <report> [--allow-empty] | badge <report> | compare <a> <b> | merge <report>... | merge-parts <projects-json> <parts-dir> <out-dir> | artifacts";

    private const string noMutants = "### Mutation: the changed files hold no mutants";

    /// <summary>Runs the command <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The command, then its arguments.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, or a usage error (exit 2).</exception>
    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => arguments switch
        {
            ["tally", var report] => await LinesAsync(Tally.Of(StrykerReport.Read(report)).Json()),
            ["summary", var report] => await LinesAsync(Summary(Tally.Of(StrykerReport.Read(report)))),
            ["summary", var report, "--allow-empty"] => await LinesAsync(AllowingEmpty(StrykerReport.Read(report))),
            ["badge", var report] => await LinesAsync(Badge(StrykerReport.Read(report))),
            ["compare", var a, var b] => await CompareAsync(StrykerReport.Read(a), StrykerReport.Read(b)),
            ["merge", _, ..] => await LinesAsync(Merged(arguments.Skip(1)).ToJsonString(Indented)),
            ["merge-parts", var projects, var parts, var into] => await MergePartsAsync(projects, parts, into, ct),
            ["artifacts"] => await LinesAsync([.. ProjectReports.Lines()]),
            _ => throw new ToolStopException(usage, 2),
        };

    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    private static string Summary(Tally tally)
        => $"### Mutation score, all projects: {tally.ScoreText}% ({tally.Detected} of {tally.Total} detected)";

    private static string AllowingEmpty(StrykerReport report)
        => report.Statuses.Values.Any(Tally.IsValid) || report.Statuses.Values.Contains("Pending") ? Summary(Tally.Of(report)) : noMutants;

    /// <summary>
    /// A shields.io endpoint payload, its colour banded by the report's own thresholds, which Stryker copies from its
    /// config, so the badge cannot drift from the gate. Both bands are required.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ToolStopException">The tally refuses, or a band is missing.</exception>
    private static string Badge(StrykerReport report)
    {
        var tally = Tally.Of(report);
        if (report.Json["thresholds"]?["high"] is not JsonValue high || !high.TryGetValue<double>(out var highBand)
            || report.Json["thresholds"]?["low"] is not JsonValue low || !low.TryGetValue<double>(out var lowBand))
        {
            throw new ToolStopException($"{report.Path} has no usable thresholds.high/.low — cannot choose a badge colour");
        }

        var colour = tally.Score switch
        {
            var score when score >= highBand => "brightgreen",
            var score when score >= lowBand => "yellow",
            _ => "red",
        };
        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["label"] = "mutation",
            ["message"] = $"{tally.ScoreText}%",
            ["color"] = colour,
        }.ToJsonString(Indented);
    }

    /// <summary>
    /// Guards the upstream defect that under-reports kills at concurrency above 1: it keeps killed plus survived constant
    /// while moving the split, so only the detected counts tell two runs apart. They are counted over the mutants valid
    /// in both runs; a mutant valid in only one (a looping mutant can crash the host under load) is named and left out.
    /// </summary>
    /// <param name="a">The first run's report.</param>
    /// <param name="b">The second run's report.</param>
    /// <exception cref="ToolStopException">A tally refuses, or the reports mutate different code.</exception>
    private async Task<int> CompareAsync(StrykerReport a, StrykerReport b)
    {
        Tally.Of(a);
        Tally.Of(b);
        var x = a.Statuses;
        var y = b.Statuses;
        if (!x.Keys.Order(StringComparer.Ordinal).SequenceEqual(y.Keys.Order(StringComparer.Ordinal)))
            throw new ToolStopException("the reports mutate different code; compare needs two runs of one commit");

        var keys = x.Keys.Order(StringComparer.Ordinal).ToList();
        foreach (var key in keys.Where(key => Tally.IsValid(x[key]) != Tally.IsValid(y[key])))
            await output.WriteLineAsync($"left out, valid in only one run: {key} ({x[key]} vs {y[key]})");
        var shared = keys.Where(key => Tally.IsValid(x[key]) && Tally.IsValid(y[key])).ToList();
        var detectedA = shared.Count(key => Tally.IsDetected(x[key]));
        var detectedB = shared.Count(key => Tally.IsDetected(y[key]));
        if (detectedA == detectedB)
            return await LinesAsync($"detected counts agree: {detectedA}");
        await log.WriteLineAsync($"detected counts diverge: {detectedA} ({a.Path}) vs {detectedB} ({b.Path})");
        await log.WriteLineAsync("The mutation measurement cannot be trusted; see docs/mutation-testing.md.");
        return 1;
    }

    private static JsonObject Merged(IEnumerable<string> paths)
    {
        var listed = paths.ToList();
        if (listed.Find(path => !File.Exists(path)) is { } missing)
            throw new ToolStopException($"report not found: {missing}");
        return ReportMerge.Merge([.. listed.Select(StrykerReport.Read)]);
    }

    /// <summary>
    /// Merges the report of each run <paramref name="projects"/> plans (<c>mutation-changed.sh --matrix</c>'s
    /// <c>projects</c>), where <see cref="ProjectReports"/> says it was downloaded under <paramref name="parts"/>, into
    /// <paramref name="into"/>'s <c>mutation-report.json</c>, beside the viewer, <c>mutation-report.html</c>. A run
    /// without a report, or a refused merge, writes nothing.
    /// </summary>
    /// <param name="projects">The plan's projects, as JSON.</param>
    /// <param name="parts">Where the artifacts were downloaded.</param>
    /// <param name="into">Where the merged report goes.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">No plan, a missing report, a refused merge, or no checkout.</exception>
    private async Task<int> MergePartsAsync(string projects, string parts, string into, CancellationToken ct)
    {
        var names = Names(projects);
        var located = ProjectReports.Located(parts, names).ToList();
        var missing = located.Where(run => !File.Exists(run.Report)).Select(run => run.Name).ToList();
        if (missing.Count > 0)
            throw new ToolStopException($"no mutation report from: {string.Join(' ', missing)}");

        var merged = Merged(located.Select(run => run.Report));
        var root = await runner.RunAsync("git", ["rev-parse", "--show-toplevel"], workingDirectory, ct);
        if (root.ExitCode != 0)
            throw new ToolStopException($"not in a checkout: {root.StandardError.Trim()}");
        Directory.CreateDirectory(into);
        await File.WriteAllTextAsync(Path.Combine(into, ProjectReports.FileName), $"{merged.ToJsonString(Indented)}\n", ct);
        File.Copy(Path.Combine(root.StandardOutput.Trim(), "scripts", "mutation-viewer.html"), Path.Combine(into, "mutation-report.html"), overwrite: true);
        return 0;
    }

    private static List<string> Names(string projects)
    {
        JsonNode? plan;
        try
        {
            plan = JsonNode.Parse(projects);
        }
        catch (JsonException)
        {
            plan = null;
        }

        return plan is JsonArray { Count: > 0 } list
            ? [.. list.Select(project => project?["name"]?.ToString() ?? throw new ToolStopException($"a planned run without a name: {project?.ToJsonString()}"))]
            : throw new ToolStopException("no mutation target list to merge against");
    }

    private async Task<int> LinesAsync(params IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
            await output.WriteLineAsync(line);
        return 0;
    }
}
