using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// Plans a UI mutation run split over CI jobs, and runs nothing: <c>.github/workflows/ui-mutation-split.yml</c> and
/// <c>docs/mutation-testing.md</c>, "The UI".
/// </summary>
/// <param name="repository">The checkout.</param>
/// <param name="scripts">The scope check.</param>
/// <param name="seeder">Seeds a baseline.</param>
/// <param name="measurement">The run's starting point.</param>
/// <param name="paths">The UI's paths.</param>
internal sealed class Planner(IRepository repository, IUiScripts scripts, Seeder seeder, Measurement measurement, UiPaths paths)
{
    /// <summary>The estimated re-tests a run must pass to be split over two shards.</summary>
    public const int SplitAbove = 200;

    /// <summary>
    /// Plans pull request <paramref name="pr"/>'s run (master's seed for none, a full sweep for 0) against
    /// <paramref name="reference"/>, and writes it to <paramref name="plan"/>.
    /// </summary>
    /// <param name="reference">The ref whose merge-base estimates a seed with an unknown commit.</param>
    /// <param name="pr">The pull request, 0 for a full sweep, <c>null</c> for none.</param>
    /// <param name="plan">The plan's path.</param>
    /// <param name="output">Where it says what it planned.</param>
    public async Task PlanAsync(string reference, int? pr, string plan, TextWriter output)
    {
        if (pr == 0)
        {
            await PlanFullAsync(plan, output);
            return;
        }

        var mergeBase = await measurement.MergeBaseAsync(reference);
        if ((await measurement.UiChangedSinceAsync(mergeBase)).Count == 0)
        {
            await output.WriteLineAsync($"nothing changed under {UiPaths.UiDirectory} since {reference}; nothing to mutate");
            new PlanFile(0, Mutate(), [], Full: false).Write(plan, null);
            return;
        }

        var commit = await measurement.SeedAsync(pr, output);
        await measurement.NoteDriftAsync(commit, output);
        var (written, estimate) = await IncrementalAsync();
        written.Write(plan, estimate);
        await output.WriteLineAsync(written.Summary(estimate));
    }

    private async Task PlanFullAsync(string plan, TextWriter output)
    {
        if (!measurement.Baseline.Exists)
            await seeder.FromMasterAsync();
        var (written, estimate) = measurement.Baseline.Exists ? await EveryMutantAsync() : (await ByLinesAsync(), null);
        written.Write(plan, estimate);
        measurement.Baseline.Discard();
        await output.WriteLineAsync(written.Summary(estimate));
    }

    private async Task<(PlanFile Plan, ShardSplit? Estimate)> IncrementalAsync()
    {
        if (!measurement.Baseline.Exists)
            return (new PlanFile(1, Mutate(), [], Full: false), null);
        var baseline = Baseline();
        var (measured, added) = await ScopeAsync(baseline);
        var lines = new Dictionary<string, IReadOnlyList<LineRange>>();
        foreach (var path in measured)
            lines[path] = await ChangedLinesAsync(baseline["files"]![path], path, [LineRange.Whole]);
        var testLines = new Dictionary<string, IReadOnlyList<LineRange>>();
        foreach (var (path, file) in baseline["testFiles"]?.AsObject() ?? [])
            testLines[path] = await ChangedLinesAsync(file, path, []);
        return Split([.. Estimates.Of(baseline, measured, lines, testLines), .. await AddedAsync(baseline, added)], full: false);
    }

    private async Task<(PlanFile Plan, ShardSplit? Estimate)> EveryMutantAsync()
    {
        var baseline = Baseline();
        var (measured, added) = await ScopeAsync(baseline);
        var every = measured.ToDictionary(path => path, _ => (IReadOnlyList<LineRange>)[LineRange.Whole]);
        return Split(
            [.. Estimates.Of(baseline, measured, every, new Dictionary<string, IReadOnlyList<LineRange>>()), .. await AddedAsync(baseline, added)],
            full: true);
    }

    private async Task<IEnumerable<FileEstimate>> AddedAsync(JsonObject baseline, IReadOnlyList<string> added)
    {
        var lines = new Dictionary<string, int>();
        foreach (var path in added)
            lines[path] = await LinesAsync(path);
        return Estimates.Added(baseline, lines);
    }

    private (PlanFile Plan, ShardSplit? Estimate) Split(IReadOnlyList<FileEstimate> estimates, bool full)
    {
        var split = ShardSplit.Of(estimates, SplitAbove);
        return (new PlanFile(split.Shards.Count, Mutate(), split.Split, full), split);
    }

    private async Task<PlanFile> ByLinesAsync()
    {
        var files = (await repository.TrackedAsync($"{UiPaths.UiDirectory}/src")).Select(UiPaths.InUi).ToList();
        var estimates = new List<FileEstimate>();
        foreach (var file in files.Except(await scripts.OutOfScopeAsync(paths, files)))
            estimates.Add(new FileEstimate(file, await LinesAsync(file)));
        var split = ShardSplit.Of(estimates.Where(file => file.Estimate > 0), 0);
        return new PlanFile(split.Shards.Count, Mutate(), split.Split, Full: true);
    }

    private async Task<(IReadOnlyList<string> Measured, IReadOnlyList<string> Added)> ScopeAsync(JsonObject baseline)
    {
        var files = baseline["files"]!.AsObject();
        var candidates = files
            .Select(file => file.Key)
            .Union((await repository.TrackedAsync($"{UiPaths.UiDirectory}/src")).Select(UiPaths.InUi))
            .Where(file => File.Exists(Path.Combine(paths.Ui, file)))
            .Order(StringComparer.Ordinal)
            .ToList();
        var scope = candidates.Except(await scripts.OutOfScopeAsync(paths, candidates)).ToList();
        return ([.. scope.Where(files.ContainsKey)], [.. scope.Where(file => !files.ContainsKey(file))]);
    }

    private async Task<int> LinesAsync(string file) => (await File.ReadAllTextAsync(Path.Combine(paths.Ui, file))).Count(c => c == '\n');

    private async Task<IReadOnlyList<LineRange>> ChangedLinesAsync(JsonNode? file, string path, IReadOnlyList<LineRange> unmeasured)
    {
        var current = Path.Combine(paths.Ui, path);
        if (!File.Exists(current))
            return [LineRange.Whole];
        if (file?["source"] is not JsonValue value || !value.TryGetValue<string>(out var source))
            return unmeasured;
        if (source == await File.ReadAllTextAsync(current))
            return [];
        using var scratch = new ScratchDirectory();
        var measured = Path.Combine(scratch.Path, "source");
        await File.WriteAllTextAsync(measured, source);
        return [.. ChangedLines.Of(await repository.DiffFilesAsync(measured, current))];
    }

    private JsonObject Baseline() => JsonNode.Parse(File.ReadAllText(measurement.Baseline.Report))!.AsObject();

    private IReadOnlyList<string> Mutate() => PlanFile.Strings(JsonNode.Parse(File.ReadAllText(paths.Config))!["mutate"]);
}
