namespace Anichron.Tools.Stryker;

/// <summary>A file a run mutates, how much of a shard's cap it takes, and what it weighs against other files.</summary>
/// <param name="Path">The file.</param>
/// <param name="Estimate">What counts towards the cap.</param>
/// <param name="Weight">What the shards are balanced by.</param>
internal sealed record FileEstimate(string Path, int Estimate, int Weight);

/// <summary>A run's split: the whole files each shard after the first takes, and each shard's estimate.</summary>
/// <param name="Split">The files of shards 2 to N, each sorted; empty for one shard.</param>
/// <param name="Total">The files' estimates together.</param>
/// <param name="Shards">Each shard's estimate.</param>
internal sealed record ShardSplit(IReadOnlyList<IReadOnlyList<string>> Split, int Total, IReadOnlyList<int> Shards)
{
    /// <summary>
    /// Splits <paramref name="files"/> over as many shards as <paramref name="cap"/> needs: heaviest first, each to the
    /// lightest shard with room for it, the lower shard on a tie. When a file finds no room, all are split anew over one
    /// shard more. A file over the cap takes a shard of its own.
    /// </summary>
    /// <param name="files">The files and their estimates.</param>
    /// <param name="cap">The estimate a shard takes at most.</param>
    public static ShardSplit Of(IEnumerable<FileEstimate> files, int cap)
    {
        var ordered = files.OrderByDescending(file => file.Weight).ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        var total = ordered.Sum(file => file.Estimate);
        var shards = Enumerable.Range(Math.Max(1, (total + cap - 1) / cap), ordered.Count + 1)
            .Select(count => Packed(ordered, count, cap))
            .First(packed => packed is not null)!;
        var used = shards.Where((shard, index) => index == 0 || shard.Files.Count > 0).ToList();
        return new ShardSplit(
            [.. used.Skip(1).Select(shard => (IReadOnlyList<string>)[.. shard.Files.Order(StringComparer.Ordinal)])],
            total,
            [.. used.Select(shard => shard.Estimate)]);
    }

    private static List<Shard>? Packed(IReadOnlyList<FileEstimate> files, int count, int cap)
    {
        var shards = Enumerable.Range(0, count).Select(_ => new Shard()).ToList();
        foreach (var file in files)
        {
            var roomiest = shards.Where(shard => shard.Files.Count == 0 || shard.Estimate + file.Estimate <= cap).MinBy(shard => shard.Weight);
            if (roomiest is null)
                return null;
            roomiest.Add(file);
        }

        return shards;
    }

    private sealed class Shard
    {
        public List<string> Files { get; } = [];

        public int Estimate { get; private set; }

        public int Weight { get; private set; }

        public void Add(FileEstimate file)
        {
            Files.Add(file.Path);
            Estimate += file.Estimate;
            Weight += file.Weight;
        }
    }
}
