namespace Anichron.Tools.Dod;

/// <summary>The <c>dod</c> tool, <see cref="DodCommand"/>.</summary>
internal static class DodTool
{
    /// <summary>Runs the tool against the worktree it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => new DodCommand(new DodGitPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)), new DodGitHubPort(new GhCli(seams.Runner, seams.WorkingDirectory)), seams.Output)
            .RunAsync(arguments, ct);
}
