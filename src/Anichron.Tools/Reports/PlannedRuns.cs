using Anichron.Tools.Stryker;

namespace Anichron.Tools.Reports;

/// <summary>A run of CI's plan (<c>Mutation/PlanEntry.cs</c>).</summary>
/// <param name="Name">Its name.</param>
/// <param name="Project">Its project.</param>
/// <param name="Mutates">The files it has to mutate; <c>null</c> when the plan names none.</param>
internal sealed record PlannedRun(string Name, string Project, IReadOnlyList<string>? Mutates);

/// <summary>Checks that a plan's runs mutated the files the plan gave them.</summary>
internal static class PlannedRuns
{
    /// <summary>
    /// Refuses a merge that would lose a file's mutants: every file a run has to mutate must be in its report, not left out
    /// by the mutate filter. Of a later shard's files, the first shard's report must mark as left out every one the shard
    /// tested, so that a mark Stryker words anew fails here instead of passing for a tested file.
    /// </summary>
    /// <param name="runs">The plan's runs, each with its report, a split run's first shard before its others.</param>
    /// <exception cref="ToolStopException">A file is lost, or the mark is not the known one.</exception>
    public static void Check(IReadOnlyList<(PlannedRun Run, StrykerReport Report)> runs)
    {
        var firsts = new Dictionary<string, (PlannedRun Run, StrykerReport Report)>();
        foreach (var (run, report) in runs)
        {
            var mutates = run.Mutates ?? [];
            Refuse(
                mutates.Where(file => report.FileAt(file) is null || StrykerReport.IsLeftOut(report.FileAt(file)!)),
                $"{run.Name} left out files it was asked to mutate");

            if (firsts.TryAdd(run.Project, (run, report)))
                continue;
            var (first, firstReport) = firsts[run.Project];
            Refuse(
                mutates.Where(file => StrykerReport.IsTested(report.FileAt(file)!)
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
