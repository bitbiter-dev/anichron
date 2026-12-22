using Anichron.Tools.Reports;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// Merges the shards a split UI mutation run ran into one incremental file: the reports checked and renumbered as
/// every merge does (<see cref="ReportJoin"/>), each file from the shard that owns it. Each refusal throws
/// <see cref="ToolStopException"/>, and nothing is written.
/// </summary>
internal static class ShardMerge
{
    /// <summary>The one schema version StrykerJS writes that the merge knows.</summary>
    public const string SchemaVersion = "1.0";

    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    /// <summary>
    /// Merges the shards <paramref name="plan"/> lists, each in <paramref name="shards"/>/&lt;n&gt;, into
    /// <paramref name="into"/>: one shard's files unchanged, its report checked; more shards' reports joined (<see cref="Join"/>) when
    /// they all recorded shard 1's commit and setup. Then it checks the plan's estimate (<see cref="CompareEstimateAsync"/>).
    /// </summary>
    /// <param name="plan">The plan's path.</param>
    /// <param name="shards">The directory of the shards' directories.</param>
    /// <param name="into">Where the merged files go.</param>
    /// <param name="output">Where it says there was nothing to merge, or warns of the estimate.</param>
    /// <exception cref="ToolStopException">The merge is refused.</exception>
    public static async Task MergeAsync(string plan, string shards, string into, TextWriter output)
    {
        if (!File.Exists(plan))
            throw ReportJoin.Refused($"no plan at {plan}");
        var read = PlanFile.Read(plan);
        if (read.Shards == 0)
        {
            await output.WriteLineAsync("the plan lists no shard; nothing to mutate");
            return;
        }

        var reports = Enumerable.Range(1, read.Shards).Select(shard => new BaselineFiles(Path.Combine(shards, Text(shard)))).ToList();
        if (reports.FindIndex(report => !report.Exists) is var missing and >= 0)
            throw ReportJoin.Refused($"shard {missing + 1} wrote no report");

        Directory.CreateDirectory(into);
        var merged = new BaselineFiles(into);
        if (read.Shards == 1)
        {
            var only = Report(reports[0]);
            ReportJoin.Check([only], SchemaVersion);
            Mutated(1, only, read.Mutate);
            File.Copy(reports[0].Report, merged.Report, overwrite: true);
            CopyMeasured(reports[0], merged);
            await CompareEstimateAsync(read, reports, only, output);
            return;
        }

        foreach (var report in reports.Skip(1))
        {
            Agree("commit", reports[0].CommitFile, report.CommitFile);
            Agree("setup", reports[0].SetupFile, report.SetupFile);
        }

        var joined = Join(read, [.. reports.Select(Report)]);
        await File.WriteAllTextAsync(merged.Report, $"{joined.ToJsonString(Indented)}\n");
        CopyMeasured(reports[0], merged);
        await CompareEstimateAsync(read, reports, joined, output);
    }

    /// <summary>
    /// Warns when the plan's estimate lands beyond <see cref="Estimates.Tolerance"/> of what the shards logged
    /// re-testing, less the ignored mutants, which the estimate leaves out; or when a shard of an incremental plan
    /// logged no count to compare. Silent for a plan without an estimate, or a full one, which reuses nothing.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="reports">Each shard's files.</param>
    /// <param name="merged">The merged report.</param>
    /// <param name="output">Where the warning goes.</param>
    private static async Task CompareEstimateAsync(PlanFile plan, IReadOnlyList<BaselineFiles> reports, JsonObject merged, TextWriter output)
    {
        var logged = reports.Select(report => report.ReTests).ToList();
        if (plan.Estimate is not { } estimate || plan.Full)
            return;
        if (logged.IndexOf(null) is var unread and >= 0)
        {
            await output.WriteLineAsync(
                $"::warning::shard {Text(unread + 1)} logged no reused count: StrykerLog no longer reads StrykerJS's log, and the estimate goes unchecked");
            return;
        }

        var ignored = Files(merged).Sum(file => file.Value!["mutants"]!.AsArray().Count(mutant => mutant!["status"]?.GetValue<string>() == "Ignored"));
        var reTested = logged.Sum(count => count!.Value) - ignored;
        if (!Estimates.IsNear(estimate, reTested))
        {
            await output.WriteLineAsync(
                $"::warning::the plan estimated {Text(estimate)} re-tests, the shards re-tested {Text(reTested)}: Estimates no longer follows StrykerJS's reuse rules");
        }
    }

    /// <summary>
    /// Joins the shards' reports: each shard after the first owns its files of the plan, shard 1 every other file in
    /// its report. The other shards' test ids are mapped onto shard 1's by test file, name and position, and mutant ids
    /// renumbered.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="reports">Each shard's report, shard 1's first.</param>
    /// <exception cref="ToolStopException">The merge is refused.</exception>
    private static JsonObject Join(PlanFile plan, IReadOnlyList<JsonObject> reports)
    {
        var one = reports[0];
        var split = plan.SplitFiles.ToHashSet();
        var others = plan.LaterShards.Select(later => (later.Shard, Report: reports[later.Shard - 1])).ToList();
        ReportJoin.Check(reports, SchemaVersion);
        Mutated(1, one, plan.MutateOf(1));
        others.ForEach(other => Mutated(other.Shard, other.Report, plan.MutateOf(other.Shard)));

        var owned = Files(one).Where(file => plan.Owns(1, file.Key)).ToList();
        foreach (var (shard, report) in others)
        {
            var stray = Files(report).Select(file => file.Key)
                .Where(path => !split.Contains(path) && owned.TrueForAll(file => file.Key != path))
                .ToList();
            if (stray.Count > 0)
                throw ReportJoin.Refused($"{string.Join(", ", stray)} is in shard {shard}'s report, but no shard owns it");
        }

        var ids = Tests(one).GroupBy(test => test.Key).ToDictionary(group => group.Key, group => group.ToList() is [var only] ? only.Id : null);
        var listed = others.SelectMany(other =>
        {
            var keys = Tests(other.Report).GroupBy(test => test.Key)
                .SelectMany(group => group.Select(test => (test.Id, test.Key, Single: group.Count() == 1)))
                .ToDictionary(test => test.Id, test => (test.Key, test.Single));
            return Files(other.Report).Where(file => plan.Owns(other.Shard, file.Key))
                .Select(file => (file.Key, File: file.Value!, TestId: (Func<string, string>)(id => Remap(other.Shard, id, ids, keys))));
        });

        var next = 0;
        string Next(string _) => Text(next++);
        var files = new JsonObject();
        foreach (var (path, file) in owned)
            files[path] = ReportJoin.Renumbered(file!, Next);
        foreach (var (path, file, testId) in listed)
            files[path] = ReportJoin.Renumbered(file, Next, testId);

        var joined = one.DeepClone().AsObject();
        joined["files"] = files;
        return joined;
    }

    private static string Remap(int shard, string id, Dictionary<string, string?> ids, Dictionary<string, (string Key, bool Single)> keys)
    {
        if (!keys.TryGetValue(id, out var test))
            throw ReportJoin.Refused($"shard {shard} names test {id}, which its report does not list");
        if (!test.Single)
            throw ReportJoin.Refused($"shard {shard} runs more than one test {test.Key}");
        return ids.GetValueOrDefault(test.Key)
            ?? throw ReportJoin.Refused($"shard {shard}'s test {test.Key} is not exactly one test of shard 1");
    }

    private static IEnumerable<(string Id, string Key)> Tests(JsonObject report)
        => (report["testFiles"]?.AsObject() ?? [])
            .SelectMany(file => (file.Value?["tests"] as JsonArray ?? []).Select(test => (
                test!["id"]!.GetValue<string>(),
                new JsonArray(
                    JsonValue.Create(file.Key),
                    test["name"]?.DeepClone(),
                    test["location"]?["start"]?["line"]?.DeepClone(),
                    test["location"]?["start"]?["column"]?.DeepClone()).ToJsonString())));

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Files(JsonObject report) => report["files"]!.AsObject();

    private static void Mutated(int shard, JsonObject report, IReadOnlyList<string> mutate)
    {
        var mutated = report["config"]?["mutate"];
        var given = new JsonArray([.. mutate.Select(entry => JsonValue.Create(entry))]);
        if (!JsonNode.DeepEquals(mutated, given))
            throw ReportJoin.Refused($"shard {shard} mutated {mutated?.ToJsonString() ?? "null"}, the plan gives it {given.ToJsonString()}");
    }

    private static void Agree(string kind, string one, string two)
    {
        if ((File.Exists(one) || File.Exists(two))
            && !(File.Exists(one) && File.Exists(two) && File.ReadAllBytes(one).SequenceEqual(File.ReadAllBytes(two))))
        {
            throw ReportJoin.Refused($"the shards recorded different {kind}s");
        }
    }

    private static void CopyMeasured(BaselineFiles from, BaselineFiles to)
    {
        foreach (var (source, target) in new[] { (from.CommitFile, to.CommitFile), (from.SetupFile, to.SetupFile) })
        {
            if (File.Exists(source))
                File.Copy(source, target, overwrite: true);
        }
    }

    private static JsonObject Report(BaselineFiles files) => JsonNode.Parse(File.ReadAllText(files.Report))!.AsObject();

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
