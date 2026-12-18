using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// Merges the shards a split UI mutation run ran into one incremental file. Each refusal throws
/// <see cref="UiMutationStopException"/>, and nothing is written.
/// </summary>
internal static class ShardMerge
{
    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    /// <summary>
    /// Merges the shards <paramref name="plan"/> lists, each in <paramref name="shards"/>/&lt;n&gt;, into
    /// <paramref name="output"/>: one shard's files unchanged; two shards' reports joined (<see cref="Join"/>), with
    /// the commit and setup both recorded.
    /// </summary>
    /// <param name="plan">The plan's path.</param>
    /// <param name="shards">The directory of the shards' directories.</param>
    /// <param name="output">Where the merged files go.</param>
    /// <param name="log">Where it says there was nothing to merge.</param>
    /// <exception cref="UiMutationStopException">The merge is refused.</exception>
    public static async Task MergeAsync(string plan, string shards, string output, TextWriter log)
    {
        if (!File.Exists(plan))
            throw Refused($"no plan at {plan}");
        var read = PlanFile.Read(plan);
        if (read.Shards == 0)
        {
            await log.WriteLineAsync("the plan lists no shard; nothing to mutate");
            return;
        }

        if (read.Shards > 2)
            throw Refused($"the plan lists {read.Shards} shards; a merge joins at most two");
        var reports = Enumerable.Range(1, read.Shards).Select(shard => new BaselineFiles(Path.Combine(shards, Text(shard)))).ToList();
        if (reports.FindIndex(report => !report.Exists) is var missing and >= 0)
            throw Refused($"shard {missing + 1} wrote no report");

        Directory.CreateDirectory(output);
        var merged = new BaselineFiles(output);
        if (read.Shards == 1)
        {
            Mutated(1, Report(reports[0]), read.Mutate);
            File.Copy(reports[0].Report, merged.Report, overwrite: true);
            CopyMeasured(reports[0], merged);
            return;
        }

        Agree("commit", reports[0].CommitFile, reports[1].CommitFile);
        Agree("setup", reports[0].SetupFile, reports[1].SetupFile);
        var joined = Join(read, Report(reports[0]), Report(reports[1]));
        await File.WriteAllTextAsync(merged.Report, $"{joined.ToJsonString(Indented)}\n");
        CopyMeasured(reports[0], merged);
    }

    /// <summary>
    /// Joins two shards' reports: shard 2 owns the plan's split files, shard 1 every other file in its report.
    /// Shard 2's test ids are mapped onto shard 1's by test file, name and position, and mutant ids renumbered.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="one">Shard 1's report.</param>
    /// <param name="two">Shard 2's report.</param>
    /// <exception cref="UiMutationStopException">The merge is refused.</exception>
    public static JsonObject Join(PlanFile plan, JsonObject one, JsonObject two)
    {
        if (!JsonNode.DeepEquals(one["schemaVersion"], two["schemaVersion"]))
            throw Refused($"the shards wrote schema versions {one["schemaVersion"]} and {two["schemaVersion"]}");
        Mutated(1, one, [.. plan.Mutate, .. plan.Split.Select(file => $"!{file}")]);
        Mutated(2, two, plan.Split);

        var owned = Files(one).Where(file => !plan.Split.Contains(file.Key)).ToList();
        var stray = Files(two).Select(file => file.Key)
            .Where(path => !plan.Split.Contains(path) && owned.TrueForAll(file => file.Key != path))
            .ToList();
        if (stray.Count > 0)
            throw Refused($"{string.Join(", ", stray)} is in shard 2's report, but neither shard owns it");

        var ids = Tests(one).GroupBy(test => test.Key).ToDictionary(group => group.Key, group => group.ToList() is [var only] ? only.Id : null);
        var keys = Tests(two).GroupBy(test => test.Key)
            .SelectMany(group => group.Select(test => (test.Id, test.Key, Single: group.Count() == 1)))
            .ToDictionary(test => test.Id, test => (test.Key, test.Single));
        var listed = Files(two).Where(file => plan.Split.Contains(file.Key)).Select(file => (file.Key, Remapped(file.Value!, ids, keys)));

        var next = 0;
        var files = new JsonObject();
        foreach (var (path, file) in owned.Select(file => (file.Key, file.Value!.DeepClone())).Concat(listed))
        {
            foreach (var mutant in file["mutants"]!.AsArray())
                mutant!["id"] = Text(next++);
            files[path] = file;
        }

        var joined = one.DeepClone().AsObject();
        joined["files"] = files;
        return joined;
    }

    private static JsonNode Remapped(JsonNode file, Dictionary<string, string?> ids, Dictionary<string, (string Key, bool Single)> keys)
    {
        var remapped = file.DeepClone();
        foreach (var mutant in remapped["mutants"]!.AsArray())
        {
            foreach (var list in new[] { "killedBy", "coveredBy" })
            {
                if (mutant![list] is JsonArray tests)
                    mutant[list] = new JsonArray([.. tests.Select(test => JsonValue.Create(Remap(test!.GetValue<string>(), ids, keys)))]);
            }
        }

        return remapped;
    }

    private static string Remap(string id, Dictionary<string, string?> ids, Dictionary<string, (string Key, bool Single)> keys)
    {
        if (!keys.TryGetValue(id, out var test))
            throw Refused($"shard 2 names test {id}, which its report does not list");
        if (!test.Single)
            throw Refused($"shard 2 runs more than one test {test.Key}");
        return ids.GetValueOrDefault(test.Key)
            ?? throw Refused($"shard 2's test {test.Key} is not exactly one test of shard 1");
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
            throw Refused($"shard {shard} mutated {mutated?.ToJsonString() ?? "null"}, the plan gives it {given.ToJsonString()}");
    }

    private static void Agree(string kind, string one, string two)
    {
        if ((File.Exists(one) || File.Exists(two))
            && !(File.Exists(one) && File.Exists(two) && File.ReadAllBytes(one).SequenceEqual(File.ReadAllBytes(two))))
        {
            throw Refused($"the shards recorded different {kind}s");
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

    private static UiMutationStopException Refused(string reason) => new($"merge refused: {reason}");
}
