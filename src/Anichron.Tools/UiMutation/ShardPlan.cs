using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.UiMutation;

/// <summary>The checks a shard runs on its plan before narrowing StrykerJS to whole files.</summary>
internal static partial class ShardPlan
{
    /// <summary>
    /// Reads the plan at <paramref name="path"/> for shard <paramref name="shard"/>, refusing: no plan; a shard it does
    /// not list; another mutate list than the config's; split files for other shards than 2 to N; such a shard with no
    /// file; a file in two shards; an entry with a comma; a split entry that is not the path of an existing file the
    /// mutate list takes.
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
        if (plan.Split.Count != plan.Shards - 1)
            throw new UiMutationStopException($"the plan splits files off for {plan.Split.Count} shards after the first of its {plan.Shards}");
        var split = plan.Split.Select((files, index) => (Shard: index + 2, Files: files)).ToList();
        if (split.Find(other => other.Files.Count == 0) is { Shard: > 0 } empty)
            throw new UiMutationStopException($"the plan splits no file off for shard {empty.Shard}");
        if (plan.Split.SelectMany(files => files).GroupBy(file => file).FirstOrDefault(file => file.Skip(1).Any()) is { } twice)
            throw new UiMutationStopException($"the plan puts {twice.Key} in more than one shard");
        if (plan.Mutate.Concat(plan.Split.SelectMany(files => files)).FirstOrDefault(entry => entry.Contains(',', StringComparison.Ordinal)) is { } comma)
            throw new UiMutationStopException($"the mutate entry {comma} holds a comma, which a narrowed list cannot carry");
        foreach (var (other, files) in split)
        {
            if (files.FirstOrDefault(entry => !IsFile(entry, paths)) is { } notFile)
                throw new UiMutationStopException($"shard {other}'s entry {notFile} is not the path of an existing file");
            if (await scripts.OutOfScopeAsync(paths, files) is [_, ..] outside)
                throw new UiMutationStopException($"shard {other}'s entries {string.Join(' ', outside)} are outside the mutate list");
        }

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
