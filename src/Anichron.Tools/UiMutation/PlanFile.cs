using Anichron.Tools.Stryker;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// A split run's plan: how many shards, the config's mutate list it was made under, the whole files each shard after
/// the first takes, and whether it is a full run. Written as <c>shards</c> (a matrix's include), <c>mutate</c>, <c>split</c>,
/// <c>estimate</c>, <c>carries</c> and, for a full run, <c>full</c>.
/// </summary>
/// <param name="Shards">The shards.</param>
/// <param name="Mutate">The mutate list.</param>
/// <param name="Split">The files of shards 2 to N.</param>
/// <param name="Full">Whether every mutant runs.</param>
internal sealed record PlanFile(int Shards, IReadOnlyList<string> Mutate, IReadOnlyList<IReadOnlyList<string>> Split, bool Full)
{
    /// <summary>The estimated re-tests of a read plan, or <c>null</c> when it has none.</summary>
    public int? Estimate { get; init; }

    /// <summary>
    /// The files the plan's directory carries to the shards beside the plan, each under its path from the checkout's top
    /// level.
    /// </summary>
    public IReadOnlyList<string> Carries { get; init; } = [];

    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    /// <summary>Every file split off for shards 2 to N.</summary>
    public IEnumerable<string> SplitFiles => Split.SelectMany(files => files);

    /// <summary>The shards after the first, each with its files.</summary>
    public IEnumerable<(int Shard, IReadOnlyList<string> Files)> LaterShards => Split.Select((files, index) => (index + 2, files));

    /// <summary>
    /// What shard <paramref name="shard"/> mutates: its own files after the first, the mutate list without every other
    /// shard's for shard 1.
    /// </summary>
    /// <param name="shard">The shard.</param>
    public IReadOnlyList<string> MutateOf(int shard) => shard > 1 ? Split[shard - 2] : [.. Mutate, .. SplitFiles.Select(file => $"!{file}")];

    /// <summary>
    /// Whether shard <paramref name="shard"/> owns <paramref name="file"/>, a path in its report: a shard after the first
    /// its own files, shard 1 every file no other shard takes.
    /// </summary>
    /// <param name="shard">The shard.</param>
    /// <param name="file">The file.</param>
    public bool Owns(int shard, string file) => shard > 1 ? Split[shard - 2].Contains(file) : !SplitFiles.Contains(file);

    /// <summary>Reads the plan at <paramref name="path"/>.</summary>
    /// <param name="path">The plan.</param>
    public static PlanFile Read(string path)
    {
        var plan = JsonNode.Parse(File.ReadAllText(path))!;
        return new PlanFile(
            plan["shards"]!.AsArray().Count,
            Strings(plan["mutate"]),
            [.. plan["split"]!.AsArray().Select(Strings)],
            plan["full"]?.GetValue<bool>() == true)
        {
            Carries = Strings(plan["carries"]),
            Estimate = plan["estimate"]?["total"]?.GetValue<int>(),
        };
    }

    /// <summary>Copies what this plan carries from <paramref name="root"/> to beside <paramref name="plan"/>.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="plan">The plan's path.</param>
    public void Pack(string root, string plan) => Copy(root, Path.GetDirectoryName(plan)!);

    /// <summary>Puts what this plan carries where it was in the checkout at <paramref name="root"/>.</summary>
    /// <param name="plan">The plan's path.</param>
    /// <param name="root">The checkout's top level.</param>
    public void Unpack(string plan, string root) => Copy(Path.GetDirectoryName(plan)!, root);

    /// <summary>The strings of a JSON array.</summary>
    /// <param name="node">The array.</param>
    public static IReadOnlyList<string> Strings(JsonNode? node) => [.. node!.AsArray().Select(entry => entry!.GetValue<string>())];

    /// <summary>Writes this plan to <paramref name="path"/>, with <paramref name="estimate"/> or <c>null</c>.</summary>
    /// <param name="path">Where.</param>
    /// <param name="estimate">Its total and each shard's re-tests.</param>
    public void Write(string path, ShardSplit? estimate)
    {
        var plan = new JsonObject
        {
            ["shards"] = new JsonArray([.. Enumerable.Range(1, Shards).Select(shard => new JsonObject { ["shard"] = shard })]),
            ["mutate"] = new JsonArray([.. Mutate.Select(entry => JsonValue.Create(entry))]),
            ["split"] = new JsonArray([.. Split.Select(files => new JsonArray([.. files.Select(entry => JsonValue.Create(entry))]))]),
            ["estimate"] = estimate is null ? null : new JsonObject
            {
                ["total"] = estimate.Total,
                ["shards"] = new JsonArray([.. estimate.Shards.Select(shard => JsonValue.Create(shard))]),
            },
            ["carries"] = new JsonArray([.. Carries.Select(file => JsonValue.Create(file))]),
        };
        if (Full)
            plan["full"] = true;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{plan.ToJsonString(Indented)}\n");
    }

    private void Copy(string from, string to)
    {
        foreach (var file in Carries)
        {
            var target = Path.Combine(to, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(from, file), target, overwrite: true);
        }
    }

    /// <summary>The plan's summary line.</summary>
    /// <param name="estimate">Its estimate, or <c>null</c>.</param>
    public string Summary(ShardSplit? estimate)
    {
        var shards = $"planned {Shards} shard{(Shards > 1 ? "s" : "")}";
        var total = estimate?.Total.ToString(CultureInfo.InvariantCulture);
        var count = Full
            ? $"{shards} of a full run: {total ?? "unestimated,"} re-tests"
            : $"{shards}: {total ?? "every mutant,"} estimated re-tests";
        return string.Concat([count, .. LaterShards.Select(later => $"; shard {later.Shard} takes {string.Join(' ', later.Files)}")]);
    }
}
