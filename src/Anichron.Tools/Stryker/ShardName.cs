using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Stryker;

/// <summary>How a split run's shards are named: the run, then <c>(1 of 3)</c>.</summary>
internal static partial class ShardName
{
    /// <summary>What stands in the brackets.</summary>
    /// <param name="shard">The shard, from 1.</param>
    /// <param name="count">How many the run has.</param>
    public static string Part(int shard, int count) => string.Create(CultureInfo.InvariantCulture, $"{shard} of {count}");

    /// <summary>The split run that <paramref name="name"/> is a shard of, or <c>null</c> when it names a whole run.</summary>
    /// <param name="name">A planned run's name.</param>
    public static string? RunOf(string name) => Shard().Match(name) is { Success: true } shard ? shard.Groups[1].Value : null;

    [GeneratedRegex(@"^(.+) \(\d+ of \d+\)$")]
    private static partial Regex Shard();
}
