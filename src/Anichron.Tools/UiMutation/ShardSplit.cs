namespace Anichron.Tools.UiMutation;

/// <summary>A run's split: the whole files each shard after the first takes, and each shard's estimated re-tests.</summary>
/// <param name="Split">The files of shards 2 to N, each sorted; empty for one shard.</param>
/// <param name="Total">The estimated re-tests.</param>
/// <param name="Shards">Each shard's estimated re-tests.</param>
internal sealed record ShardSplit(IReadOnlyList<IReadOnlyList<string>> Split, int Total, IReadOnlyList<int> Shards)
{
    /// <summary>
    /// Splits <paramref name="files"/> over as many shards as <paramref name="cap"/> re-tests each need: heaviest first,
    /// each to the lightest shard with room for it, the lower shard on a tie. A file no shard has room for opens another,
    /// and one over the cap takes a shard of its own.
    /// </summary>
    /// <param name="files">The files and their estimates.</param>
    /// <param name="cap">The re-tests a shard takes at most.</param>
    public static ShardSplit Of(IEnumerable<FileEstimate> files, int cap)
    {
        var ordered = files.OrderByDescending(file => file.Weight).ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        var total = ordered.Sum(file => file.Estimate);
        var shards = Enumerable.Range(0, Math.Max(1, (total + cap - 1) / cap)).Select(_ => new Shard()).ToList();
        foreach (var file in ordered)
        {
            var shard = shards.Where(shard => shard.Files.Count == 0 || shard.Estimate + file.Estimate <= cap).MinBy(shard => shard.Weight);
            if (shard is null)
            {
                shard = new Shard();
                shards.Add(shard);
            }

            shard.Add(file);
        }

        var used = shards.Take(1).Concat(shards.Skip(1).Where(shard => shard.Files.Count > 0)).ToList();
        return new ShardSplit(
            [.. used.Skip(1).Select(shard => (IReadOnlyList<string>)[.. shard.Files.Order(StringComparer.Ordinal)])],
            total,
            [.. used.Select(shard => shard.Estimate)]);
    }

    private sealed class Shard
    {
        public List<string> Files { get; } = [];

        public int Estimate { get; private set; }

        public long Weight { get; private set; }

        public void Add(FileEstimate file)
        {
            Files.Add(file.Path);
            Estimate += file.Estimate;
            Weight += file.Weight;
        }
    }
}
