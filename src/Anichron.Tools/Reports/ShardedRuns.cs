using Anichron.Tools.Stryker;

namespace Anichron.Tools.Reports;

/// <summary>A run of CI's plan (<c>Mutation/PlanEntry.cs</c>).</summary>
/// <param name="Name">Its name.</param>
/// <param name="Takes">The files a shard after a split run's first takes from it; <c>null</c> for any other run.</param>
internal sealed record PlannedRun(string Name, IReadOnlyList<string>? Takes);

/// <summary>Checks that the shards of a plan's split runs tested the files the plan gave them.</summary>
internal static class ShardedRuns
{
    /// <summary>
    /// Refuses a merge that would lose a file's mutants: every file a shard takes from the first shard must be in its own
    /// report, not left out by the mutate filter. Of those, the first shard's report must mark as left out every one the
    /// shard tested, so that a mark Stryker words anew fails here instead of passing for a tested file.
    /// </summary>
    /// <param name="runs">The plan's runs in its order, a split run's shards one after another, each with its report.</param>
    /// <exception cref="ToolStopException">A file is lost, or the mark is not the known one.</exception>
    public static void Check(IReadOnlyList<(PlannedRun Run, StrykerReport Report)> runs)
    {
        foreach (var (index, (run, report)) in runs.Index())
        {
            var takes = run.Takes ?? [];
            var (first, firstReport) = runs.Take(index + 1).Last(shard => shard.Run.Takes is null);
            Refuse(
                takes.Where(file => report.FileAt(file) is null || StrykerReport.IsLeftOut(report.FileAt(file)!)),
                $"{run.Name} left out files that only it takes");
            Refuse(
                takes.Where(file => StrykerReport.IsTested(report.FileAt(file)!)
                    && (firstReport.FileAt(file) is null || !StrykerReport.IsLeftOut(firstReport.FileAt(file)!))),
                $"{first.Name} does not mark as left out what {run.Name} tested");
        }
    }

    private static void Refuse(IEnumerable<string> files, string what)
    {
        var named = string.Join(", ", files);
        if (named.Length > 0)
            throw ReportJoin.Refused($"{what}: {named}");
    }
}
