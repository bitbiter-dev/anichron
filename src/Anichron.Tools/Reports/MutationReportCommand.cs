using Anichron.Tools.Stryker;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Reports;

/// <summary>
/// The <c>mutation-report</c> tool: the backend's Stryker reports in CI (<c>scripts/tools.sh mutation-report</c>).
/// Every number it prints goes through <see cref="Tally.Of"/>.
/// </summary>
/// <param name="checkout">The checkout the tool was started in.</param>
/// <param name="output">Its standard output.</param>
/// <param name="log">Its messages.</param>
internal sealed class MutationReportCommand(ICheckout checkout, TextWriter output, TextWriter log)
{
    private const string usage =
        "usage: mutation-report tally <report> | summary <report> [--allow-empty] [--enforce] | badge <report> | compare <a> <b> | merge <report>... | merge-parts <projects-json> <parts-dir> <out-dir> | shards <projects-json> <parts-dir> <summary-file> | retest-args <report> -- <argument>... | retest <report> <retest-report> | artifacts";

    private const string allowEmpty = "--allow-empty";
    private const string enforce = "--enforce";

    private const string noMutants = "### Mutation: the changed files hold no mutants";

    /// <summary>Runs the command <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The command, then its arguments.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, or a usage error (exit 2).</exception>
    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => arguments switch
        {
            ["tally", var report] => await LinesAsync(Tally.Of(StrykerReport.Read(report)).Json()),
            ["summary", var report, ..] when arguments.Skip(2).All(option => option is allowEmpty or enforce)
                => await SummaryAsync(StrykerReport.Read(report), arguments.Contains(allowEmpty), arguments.Contains(enforce)),
            ["badge", var report] => await LinesAsync(Badge(StrykerReport.Read(report))),
            ["compare", var a, var b] => await CompareAsync(StrykerReport.Read(a), StrykerReport.Read(b)),
            ["merge", _, ..] => await LinesAsync(Merged(arguments.Skip(1)).ToJsonString(Indented)),
            ["merge-parts", var projects, var parts, var into] => await MergePartsAsync(projects, parts, into, ct),
            ["shards", var projects, var parts, var summary] => await ShardsAsync(projects, parts, summary, ct),
            ["retest-args", var report, "--", ..] => await LinesAsync(ReportRetest.Arguments(StrykerReport.Read(report), [.. arguments.Skip(3)])),
            ["retest", var report, var retest] => await RetestAsync(StrykerReport.Read(report), retest, ct),
            ["artifacts"] => await LinesAsync([.. ProjectReports.Lines()]),
            _ => throw new ToolStopException(usage, 2),
        };

    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    private static string Summary(Tally tally, string scope = "all projects")
        => $"### Mutation score, {scope}: {tally.ScoreText}% ({tally.Detected} of {tally.Total} detected)";

    /// <summary>Prints the score of <paramref name="report"/> and what no test detected.</summary>
    /// <param name="report">The report.</param>
    /// <param name="allowsEmpty">Whether a report without a mutant to test passes.</param>
    /// <param name="enforces">Whether a mutant no test detected fails.</param>
    /// <exception cref="ToolStopException">The tally refuses, or an enforced score is below 100%.</exception>
    private async Task<int> SummaryAsync(StrykerReport report, bool allowsEmpty, bool enforces)
    {
        if (allowsEmpty && report.Statuses.Values.All(Tally.IsUntested))
            return await LinesAsync(noMutants);

        await LinesAsync(Scored(report));
        var tally = Tally.Of(report);
        return enforces && tally.Detected < tally.Total
            ? throw new ToolStopException($"{tally.Total - tally.Detected} mutant(s) no test detected; the gate is 100%")
            : 0;
    }

    /// <summary>The score of <paramref name="report"/>, then a table of the mutants no test detected, if any.</summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ToolStopException">The tally refuses.</exception>
    private static IEnumerable<string> Scored(StrykerReport report)
    {
        var tally = Tally.Of(report);
        return tally.Detected == tally.Total
            ? [Summary(tally)]
            :
            [
                Summary(tally),
                "",
                "| Undetected mutant | Mutator | Status |",
                "|---|---|---|",
                .. report.AllMutants.Where(mutant => Tally.IsValid(mutant.Status) && !Tally.IsDetected(mutant.Status))
                    .Select(mutant => $"| {mutant.Place} | {mutant.Mutant["mutatorName"]} | {mutant.Status} |"),
            ];
    }

    /// <summary>
    /// A shields.io endpoint payload, its colour banded by the thresholds Stryker copies from its config into the
    /// report. Both bands are required.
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
    /// Compares the detected counts of two runs of one commit (<c>docs/mutation-testing.md</c>, "The divergence
    /// check"), over the mutants valid in both; a mutant valid in only one is named and left out.
    /// </summary>
    /// <param name="a">The first run's report.</param>
    /// <param name="b">The second run's report.</param>
    /// <exception cref="ToolStopException">A tally refuses, or the reports mutate different code.</exception>
    private async Task<int> CompareAsync(StrykerReport a, StrykerReport b)
    {
        Tally.Of(a);
        Tally.Of(b);
        var first = a.Statuses;
        var second = b.Statuses;
        if (!first.Keys.Order(StringComparer.Ordinal).SequenceEqual(second.Keys.Order(StringComparer.Ordinal)))
            throw new ToolStopException("the reports mutate different code; compare needs two runs of one commit");

        var keys = first.Keys.Order(StringComparer.Ordinal).ToList();
        foreach (var key in keys.Where(key => Tally.IsValid(first[key]) != Tally.IsValid(second[key])))
            await output.WriteLineAsync($"left out, valid in only one run: {key} ({first[key]} vs {second[key]})");
        var shared = keys.Where(key => Tally.IsValid(first[key]) && Tally.IsValid(second[key])).ToList();
        var detectedA = shared.Count(key => Tally.IsDetected(first[key]));
        var detectedB = shared.Count(key => Tally.IsDetected(second[key]));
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
    /// without a report, one that left out a file it has to mutate (<see cref="PlannedRuns"/>), or a refused merge writes
    /// nothing.
    /// </summary>
    /// <param name="projects">The plan's projects, as JSON.</param>
    /// <param name="parts">Where the artifacts were downloaded.</param>
    /// <param name="into">Where the merged report goes.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">No plan, a missing report, a refused merge, or no checkout.</exception>
    private async Task<int> MergePartsAsync(string projects, string parts, string into, CancellationToken ct)
    {
        var runs = Runs(projects);
        var located = ProjectReports.Located(parts, [.. runs.Select(run => run.Name)]).ToList();
        var missing = located.Where(run => !File.Exists(run.Report)).Select(run => run.Name).ToList();
        if (missing.Count > 0)
        {
            throw new ToolStopException(ProjectReports.ArrivedAlone(parts)
                ? $"one mutation report arrived, without its name, of: {string.Join(' ', missing)}"
                : $"no mutation report from: {string.Join(' ', missing)}");
        }

        var reports = located.ConvertAll(run => StrykerReport.Read(run.Report));
        PlannedRuns.Check([.. runs.Zip(reports)]);
        var merged = ReportMerge.Merge(reports);
        var root = await checkout.TopLevelAsync(ct);
        Directory.CreateDirectory(into);
        await File.WriteAllTextAsync(Path.Combine(into, ProjectReports.FileName), $"{merged.ToJsonString(Indented)}\n", ct);
        File.Copy(Path.Combine(root, "scripts", "mutation-viewer.html"), Path.Combine(into, "mutation-report.html"), overwrite: true);
        return 0;
    }

    /// <summary>
    /// Appends how even each split run's shards are (<see cref="ShardEvenness"/>) to <paramref name="summary"/>, and prints
    /// a warning for each uneven one. A plan without a split run says nothing.
    /// </summary>
    /// <param name="projects">The plan's projects, as JSON.</param>
    /// <param name="parts">Where the artifacts were downloaded.</param>
    /// <param name="summary">The job's summary file.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">No plan, or a missing report.</exception>
    private async Task<int> ShardsAsync(string projects, string parts, string summary, CancellationToken ct)
    {
        var runs = ProjectReports.Located(parts, [.. Runs(projects).Select(run => run.Name)]);
        var splits = ShardEvenness.Of(runs.Select(run => (run.Name, StrykerReport.Read(run.Report)))).ToList();
        await File.AppendAllLinesAsync(summary, splits.SelectMany(split => split.Summary()), ct);
        return await LinesAsync(splits.Select(split => split.Warning()).OfType<string>());
    }

    /// <summary>
    /// Splices the results of <paramref name="retest"/> into <paramref name="report"/>'s file
    /// (<see cref="ReportRetest.Splice"/>), prints each retested mutant, and writes the project's score with them over
    /// the report's <c>.md</c>, where Stryker's summary of the first pass was. A refusal stands there in the score's place.
    /// </summary>
    /// <param name="report">The run's report.</param>
    /// <param name="retest">The path of the retest's report.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, or a retested mutant that is not detected.</exception>
    private async Task<int> RetestAsync(StrykerReport report, string retest, CancellationToken ct)
    {
        var summary = Path.ChangeExtension(report.Path, ".md");
        IReadOnlyList<ReportedMutant> retested;
        try
        {
            retested = ReportRetest.Splice(report, StrykerReport.Read(retest));
        }
        catch (ToolStopException refusal)
        {
            var named = $"{refusal.Message}\n{ProjectScore(report).Text}";
            await File.WriteAllTextAsync(summary, $"{named}\n", ct);
            throw new ToolStopException(named);
        }

        await File.WriteAllTextAsync(report.Path, $"{report.Json.ToJsonString(Indented)}\n", ct);
        var table = RetestTable(retested);
        await LinesAsync(table);
        var (score, refused) = ProjectScore(report);
        await File.WriteAllTextAsync(summary, $"{score}\n\n{table}\n", ct);

        var undetected = retested.Where(mutant => !Tally.IsDetected(mutant.Status)).ToList();
        if (undetected.Count > 0)
        {
            throw new ToolStopException(
                $"{report.Path} has {undetected.Count} retested mutant(s) no test detected:\n{string.Join('\n', undetected.Select(mutant => $"  {mutant.Named} ({mutant.Status})"))}");
        }

        return refused is null ? 0 : throw refused;
    }

    private static (string Text, ToolStopException? Refused) ProjectScore(StrykerReport report)
    {
        try
        {
            return (Summary(Tally.Of(report), Path.GetFileName(report.Json["projectRoot"]!.ToString())), null);
        }
        catch (ToolStopException refusal)
        {
            return (refusal.Message, refusal);
        }
    }

    private static string RetestTable(IEnumerable<ReportedMutant> retested)
        => string.Join('\n',
        [
            "| Retested mutant | Mutator | Result | Reason |",
            "|---|---|---|---|",
            .. retested.Select(mutant => $"| {mutant.Place} | {mutant.Mutant["mutatorName"]} "
                + $"| {mutant.Status} | {mutant.Reason?.Replace("|", "\\|", StringComparison.Ordinal) ?? "—"} |"),
        ]);

    private static List<PlannedRun> Runs(string projects)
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
            ? [.. list.Select(project => new PlannedRun(
                Required(project, "name"),
                Required(project, "project"),
                project!["mutates"] is JsonArray mutates ? [.. mutates.Select(file => file!.ToString())] : null))]
            : throw new ToolStopException("no mutation target list to merge against");
    }

    private static string Required(JsonNode? project, string field)
        => project?[field]?.ToString() ?? throw new ToolStopException($"a planned run without a {field}: {project?.ToJsonString()}");

    private Task<int> LinesAsync(params IEnumerable<string> lines) => Lines.WriteAsync(output, lines);
}
