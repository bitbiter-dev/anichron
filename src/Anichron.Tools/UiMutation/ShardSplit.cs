namespace Anichron.Tools.UiMutation;

/// <summary>A run's split: the whole files shard 2 takes (none for one shard), and each shard's estimated re-tests.</summary>
/// <param name="Split">Shard 2's files, sorted; empty for one shard.</param>
/// <param name="Total">The estimated re-tests.</param>
/// <param name="Shards">Each shard's estimated re-tests.</param>
internal sealed record ShardSplit(IReadOnlyList<string> Split, int Total, IReadOnlyList<int> Shards)
{
    /// <summary>
    /// Splits <paramref name="files"/> over two shards when their total passes <paramref name="above"/>: largest first,
    /// each to the lighter shard, shard 1 on a tie.
    /// </summary>
    /// <param name="files">The files and their estimates.</param>
    /// <param name="above">The total a split needs to pass.</param>
    public static ShardSplit Of(IEnumerable<FileEstimate> files, int above)
    {
        var (one, two, split) = (0, 0, new List<string>());
        foreach (var file in files.OrderByDescending(file => file.Estimate).ThenBy(file => file.Path, StringComparer.Ordinal))
        {
            if (two < one)
            {
                two += file.Estimate;
                split.Add(file.Path);
            }
            else
            {
                one += file.Estimate;
            }
        }

        var total = one + two;
        return total > above && split.Count > 0
            ? new ShardSplit([.. split.Order(StringComparer.Ordinal)], total, [one, two])
            : new ShardSplit([], total, [total]);
    }
}
