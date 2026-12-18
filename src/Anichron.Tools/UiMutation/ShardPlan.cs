using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.UiMutation;

/// <summary>The checks a shard runs on its plan before narrowing StrykerJS to whole files.</summary>
internal static partial class ShardPlan
{
    /// <summary>
    /// Reads the plan at <paramref name="path"/> for shard <paramref name="shard"/>, refusing: no plan; a shard it does
    /// not list; another mutate list than the config's; two shards with no file split off; an entry with a comma; a
    /// split entry that is not the path of an existing file the mutate list takes.
    /// </summary>
    /// <param name="path">The plan.</param>
    /// <param name="shard">The shard's number, as given.</param>
    /// <param name="paths">The UI's paths.</param>
    /// <param name="scripts">The scope check.</param>
    /// <exception cref="UiMutationStopException">The plan is refused.</exception>
    public static async Task<(PlanFile Plan, int Shard)> CheckAsync(string path, string shard, UiPaths paths, IUiScripts scripts)
    {
        if (!File.Exists(path))
            throw new UiMutationStopException($"no plan at {path}");
        var plan = PlanFile.Read(path);
        if (!int.TryParse(shard, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1 || number > plan.Shards)
            throw new UiMutationStopException($"shard {shard} is not one of the plan's {plan.Shards}");
        if (!plan.Mutate.SequenceEqual(PlanFile.Strings(JsonNode.Parse(await File.ReadAllTextAsync(paths.Config))!["mutate"])))
            throw new UiMutationStopException("the plan was made under another mutate list than stryker.config.json's");
        if (plan.Shards != 1 && plan.Split.Count == 0)
            throw new UiMutationStopException("the plan splits no file off for shard 2");
        if (plan.Mutate.Concat(plan.Split).FirstOrDefault(entry => entry.Contains(',', StringComparison.Ordinal)) is { } comma)
            throw new UiMutationStopException($"the mutate entry {comma} holds a comma, which a narrowed list cannot carry");
        if (plan.Split.FirstOrDefault(entry => !IsFile(entry, paths)) is { } notFile)
            throw new UiMutationStopException($"shard 2's entry {notFile} is not the path of an existing file");
        if (await scripts.OutOfScopeAsync(paths, plan.Split) is [_, ..] outside)
            throw new UiMutationStopException($"shard 2's entries {string.Join(' ', outside)} are outside the mutate list");
        return (plan, number);
    }

    private static bool IsFile(string entry, UiPaths paths)
        => PlainPath().IsMatch(entry)
            && !entry.StartsWith('/')
            && !$"/{entry}/".Contains("/../", StringComparison.Ordinal)
            && File.Exists(Path.Combine(paths.Ui, entry));

    [GeneratedRegex("^[A-Za-z0-9._/-]+$")]
    private static partial Regex PlainPath();
}
