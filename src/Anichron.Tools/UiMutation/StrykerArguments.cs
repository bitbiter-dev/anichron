namespace Anichron.Tools.UiMutation;

/// <summary>
/// Every argument the UI mutation commands pass StrykerJS: the one place <c>scripts/ui-mutation-guard.sh</c> allows
/// a flag that changes what a run measures.
/// </summary>
internal static class StrykerArguments
{
    /// <summary>A local or pull request run: every mutant regardless of the baseline with <paramref name="all"/>.</summary>
    /// <param name="all">Whether every mutant runs.</param>
    public static IReadOnlyList<string> Changed(bool all) => all ? ["--force"] : [];

    /// <summary>
    /// Shard <paramref name="shard"/> of <paramref name="plan"/>, checked (<see cref="ShardPlan"/>): a shard after the
    /// first on exactly its files, shard 1 on the mutate list without every other shard's, a single shard on the list;
    /// every mutant in a full plan.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="shard">The shard.</param>
    public static IReadOnlyList<string> Shard(PlanFile plan, int shard)
    {
        List<string> arguments = plan.Full ? ["--force"] : [];
        if (plan.Shards > 1)
        {
            var mutate = shard > 1 ? plan.Split[shard - 2] : [.. plan.Mutate, .. plan.Split.SelectMany(files => files).Select(file => $"!{file}")];
            arguments.AddRange(["--mutate", string.Join(',', mutate)]);
        }

        return arguments;
    }
}
