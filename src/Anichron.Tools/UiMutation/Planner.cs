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
/// <param name="ct">Stops its git calls.</param>
internal sealed class Planner(IRepository repository, IUiScripts scripts, Seeder seeder, Measurement measurement, UiPaths paths, CancellationToken ct)
{
    /// <summary>The estimated re-tests a shard takes at most, or the source lines without a baseline.</summary>
    public const int ShardCap = 1000;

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
            Write(new PlanFile(0, Mutate(), [], Full: false), plan, null);
            return;
        }

        var commit = await measurement.SeedAsync(pr, output);
        await measurement.NoteDriftAsync(commit, output);
        KillerHints.Write(measurement.Baseline, paths);
        var (written, estimate) = await IncrementalAsync();
        Write(written, plan, estimate);
        await output.WriteLineAsync(written.Summary(estimate));
    }

    private async Task PlanFullAsync(string plan, TextWriter output)
    {
        if (!measurement.Baseline.Exists)
            await seeder.FromMasterAsync();
        var (written, estimate) = measurement.Baseline.Exists ? await EveryMutantAsync() : (await ByLinesAsync(full: true), null);
        KillerHints.Write(measurement.Baseline, paths);
        measurement.Baseline.Discard();
        Write(written, plan, estimate);
        await output.WriteLineAsync(written.Summary(estimate));
    }

    private async Task<(PlanFile Plan, ShardSplit? Estimate)> IncrementalAsync()
    {
        if (!measurement.Baseline.Exists)
            return (await ByLinesAsync(full: false), null);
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
        var split = ShardSplit.Of(estimates, ShardCap);
        return (new PlanFile(split.Shards.Count, Mutate(), split.Split, full), split);
    }

    private async Task<PlanFile> ByLinesAsync(bool full)
    {
        var unmeasured = new JsonObject { ["files"] = new JsonObject() };
        var (_, added) = await ScopeAsync(unmeasured);
        return Split([.. await AddedAsync(unmeasured, added)], full).Plan;
    }

    private async Task<(IReadOnlyList<string> Measured, IReadOnlyList<string> Added)> ScopeAsync(JsonObject baseline)
    {
        var files = baseline["files"]!.AsObject();
        var candidates = files
            .Select(file => file.Key)
            .Union((await repository.TrackedAsync($"{UiPaths.UiDirectory}/src", ct)).Select(UiPaths.InUi))
            .Where(file => File.Exists(Path.Combine(paths.Ui, file)))
            .Order(StringComparer.Ordinal)
            .ToList();
        var scope = candidates.Except(await scripts.OutOfScopeAsync(paths, candidates, ct)).ToList();
        return ([.. scope.Where(files.ContainsKey)], [.. scope.Where(file => !files.ContainsKey(file))]);
    }

    private async Task<int> LinesAsync(string file) => Estimates.Lines(await File.ReadAllTextAsync(Path.Combine(paths.Ui, file)));

    private async Task<IReadOnlyList<LineRange>> ChangedLinesAsync(JsonNode? file, string path, IReadOnlyList<LineRange> whenUnmeasured)
    {
        var current = Path.Combine(paths.Ui, path);
        if (!File.Exists(current))
            return [LineRange.Whole];
        if (Estimates.Source(file) is not { } source)
            return whenUnmeasured;
        if (source == await File.ReadAllTextAsync(current))
            return [];
        using var scratch = new ScratchDirectory();
        var measured = Path.Combine(scratch.Path, "source");
        await File.WriteAllTextAsync(measured, source);
        return [.. ChangedLines.Of(await repository.DiffFilesAsync(measured, current, ct))];
    }

    private void Write(PlanFile file, string plan, ShardSplit? estimate) => (file with { Carries = Carried(plan) }).Write(plan, estimate);

    /// <summary>
    /// What the plan's artifact carries to the shards: the plan, and the hints file the config names and the seed's
    /// files when they exist.
    /// </summary>
    /// <param name="plan">The plan's path.</param>
    private IReadOnlyList<string> Carried(string plan)
    {
        var hints = KillerHints.FileIn(paths);
        return [.. new[] { plan }.Concat(File.Exists(hints) ? [hints] : []).Concat(measurement.Baseline.Present)
            .Select(file => Path.GetRelativePath(paths.Root, file))];
    }

    private JsonObject Baseline() => JsonNode.Parse(File.ReadAllText(measurement.Baseline.Report))!.AsObject();

    private IReadOnlyList<string> Mutate() => PlanFile.Strings(JsonNode.Parse(File.ReadAllText(paths.Config))!["mutate"]);
}
