using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.MutationRuns;

/// <summary>The <c>mutation-runs</c> tool (<c>scripts/mutation-runs.sh</c>), <see cref="RunsReport"/>.</summary>
internal static class MutationRunsTool
{
    /// <summary>Prints the report on the runs recorded from every worktree of the checkout it was started in.</summary>
    /// <param name="arguments">Its arguments: none.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A usage error (exit 2).</exception>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
    {
        if (arguments.Count > 0)
            throw new ToolStopException("usage: scripts/mutation-runs.sh", 2);
        var store = new RunStore(await new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log).CommonDirectoryAsync(ct));
        return await Lines.WriteAsync(seams.Output, [.. RunsReport.Of(store.Read()), $"The records, a JSON file for each run: {store.Folder}"]);
    }
}
