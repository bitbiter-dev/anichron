using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// A split run's plan: how many shards, the config's mutate list it was made under, the whole files each shard after
/// the first takes, and whether it is a full run. Written as <c>shards</c> (a matrix's include), <c>mutate</c>, <c>split</c>,
/// <c>estimate</c> and, for a full run, <c>full</c>.
/// </summary>
/// <param name="Shards">The shards.</param>
/// <param name="Mutate">The mutate list.</param>
/// <param name="Split">The files of shards 2 to N.</param>
/// <param name="Full">Whether every mutant runs.</param>
internal sealed record PlanFile(int Shards, IReadOnlyList<string> Mutate, IReadOnlyList<IReadOnlyList<string>> Split, bool Full)
{
    private static JsonSerializerOptions Indented => new() { WriteIndented = true };

    /// <summary>Reads the plan at <paramref name="path"/>.</summary>
    /// <param name="path">The plan.</param>
    public static PlanFile Read(string path)
    {
        var plan = JsonNode.Parse(File.ReadAllText(path))!;
        return new PlanFile(
            plan["shards"]!.AsArray().Count,
            Strings(plan["mutate"]),
            [.. plan["split"]!.AsArray().Select(Strings)],
            plan["full"]?.GetValue<bool>() == true);
    }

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
        };
        if (Full)
            plan["full"] = true;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{plan.ToJsonString(Indented)}\n");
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
        return string.Concat([count, .. Split.Select((files, index) => $"; shard {index + 2} takes {string.Join(' ', files)}")]);
    }
}
