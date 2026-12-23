namespace Anichron.Tools.NextWork;

/// <summary>The <c>next-work</c> tool, <see cref="NextWorkCommand"/>.</summary>
internal static class NextWorkTool
{
    /// <summary>Runs the tool against the checkout it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => NextWorkCommand.RunAsync(
            arguments,
            new GitHubSnapshot(
                new IssueTrackerPort(new GhCli(seams.Runner, seams.WorkingDirectory)),
                new WorktreesPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)),
                new LabelScripts(seams.Runner, seams.WorkingDirectory)),
            seams.Output,
            ct);
}
