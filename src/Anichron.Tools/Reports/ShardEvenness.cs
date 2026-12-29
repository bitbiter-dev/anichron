using Anichron.Tools.Stryker;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Reports;

/// <summary>
/// How evenly a split run's shards share its work, by the tests that cover each shard's mutants: read from the reports,
/// so a slow runner does not change it.
/// </summary>
/// <param name="run">The split run.</param>
/// <param name="shards">Its shards.</param>
internal sealed class ShardEvenness(string run, IReadOnlyList<ShardWork> shards)
{
    /// <summary>The largest shard's covering tests over the average above which <see cref="Warning"/> speaks.</summary>
    private const double limit = 1.3;

    private ShardWork Largest => shards.MaxBy(shard => shard.CoveringTests)!;

    private double Ratio
    {
        get
        {
            var total = shards.Sum(shard => shard.CoveringTests);
            return total == 0 ? 1 : (double)Largest.CoveringTests * shards.Count / total;
        }
    }

    private string RatioText => Ratio.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The evenness of each split run among <paramref name="reports"/>.</summary>
    /// <param name="reports">The plan's runs, each by its name with its report.</param>
    public static IEnumerable<ShardEvenness> Of(IEnumerable<(string Name, StrykerReport Report)> reports)
        => reports.Where(shard => ShardName.RunOf(shard.Name) is not null)
            .GroupBy(shard => ShardName.RunOf(shard.Name)!)
            .Select(split => new ShardEvenness(split.Key, [.. split.Select(shard => ShardWork.Of(shard.Name, shard.Report))]));

    /// <summary>Every shard's work as a Markdown table, then the largest shard's covering tests over the average.</summary>
    public IEnumerable<string> Summary()
        => [
            $"### Mutation shards of {run}",
            "",
            "| Shard | Mutants | Covering tests | Timeouts |",
            "|---|---|---|---|",
            .. shards.Select(shard => string.Create(
                CultureInfo.InvariantCulture, $"| {shard.Name} | {shard.Mutants} | {shard.CoveringTests} | {shard.Timeouts} |")),
            "",
            $"The largest shard has {RatioText} times the average shard's covering tests.",
            "",
        ];

    /// <summary>A GitHub warning when the largest shard is over the limit, else <c>null</c>.</summary>
    public string? Warning()
        => Ratio > limit
            ? $"::warning::the shards of {run} are uneven: {Largest.Name} has {RatioText} times the average shard's covering tests, most of them in {Largest.HeaviestFile}"
            : null;
}

/// <summary>What one shard tested.</summary>
/// <param name="Name">The shard.</param>
/// <param name="Mutants">The mutants it tested.</param>
/// <param name="CoveringTests">The tests that cover each, summed.</param>
/// <param name="Timeouts">How many timed out.</param>
/// <param name="HeaviestFile">The file with the most covering tests, or <c>null</c> when it tested none.</param>
internal sealed record ShardWork(string Name, int Mutants, int CoveringTests, int Timeouts, string? HeaviestFile)
{
    /// <summary>The work in <paramref name="report"/>.</summary>
    /// <param name="name">The shard.</param>
    /// <param name="report">Its report.</param>
    public static ShardWork Of(string name, StrykerReport report)
    {
        var tested = report.AllMutants.Where(mutant => !Tally.IsUntested(mutant.Status)).ToList();
        return new ShardWork(
            name,
            tested.Count,
            tested.Sum(CoveringTestsOf),
            tested.Count(mutant => mutant.Status == "Timeout"),
            tested.GroupBy(mutant => mutant.File).MaxBy(file => file.Sum(CoveringTestsOf))?.Key);
    }

    private static int CoveringTestsOf(ReportedMutant mutant) => (mutant.Mutant["coveredBy"] as JsonArray)?.Count ?? 0;
}
