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
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The plan is refused.</exception>
    public static async Task<(PlanFile Plan, int Shard)> CheckAsync(string path, string shard, UiPaths paths, IUiScripts scripts, CancellationToken ct)
    {
        if (!File.Exists(path))
            throw new ToolStopException($"no plan at {path}");
        var plan = PlanFile.Read(path);
        if (!int.TryParse(shard, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1 || number > plan.Shards)
            throw new ToolStopException($"shard {shard} is not one of the plan's {plan.Shards}");
        if (!plan.Mutate.SequenceEqual(PlanFile.Strings(JsonNode.Parse(await File.ReadAllTextAsync(paths.Config, ct))!["mutate"])))
            throw new ToolStopException("the plan was made under another mutate list than stryker.config.json's");
        if (plan.Split.Count != plan.Shards - 1)
            throw new ToolStopException($"the plan splits files off for {plan.Split.Count} shards after the first of its {plan.Shards}");
        if (plan.LaterShards.Where(later => later.Files.Count == 0).Select(later => (int?)later.Shard).FirstOrDefault() is { } empty)
            throw new ToolStopException($"the plan splits no file off for shard {empty}");
        if (plan.SplitFiles.GroupBy(file => file).FirstOrDefault(file => file.Skip(1).Any()) is { } twice)
            throw new ToolStopException($"the plan puts {twice.Key} in more than one shard");
        if (plan.Mutate.Concat(plan.SplitFiles).FirstOrDefault(entry => entry.Contains(',', StringComparison.Ordinal)) is { } comma)
            throw new ToolStopException($"the mutate entry {comma} holds a comma, which a narrowed list cannot carry");
        foreach (var (other, files) in plan.LaterShards)
        {
            if (files.FirstOrDefault(entry => !IsFile(entry, paths)) is { } notFile)
                throw new ToolStopException($"shard {other}'s entry {notFile} is not the path of an existing file");
            if (await scripts.OutOfScopeAsync(paths, files, ct) is [_, ..] outside)
                throw new ToolStopException($"shard {other}'s entries {string.Join(' ', outside)} are outside the mutate list");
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
