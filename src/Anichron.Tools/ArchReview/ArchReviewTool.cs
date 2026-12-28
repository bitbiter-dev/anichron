namespace Anichron.Tools.ArchReview;

/// <summary>The <c>arch-review</c> tool, <see cref="ReviewCommand"/>.</summary>
internal static class ArchReviewTool
{
    /// <summary>Runs the tool against the checkout it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => new ReviewCommand(
            new ReviewGitPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)),
            new ReviewTrackerPort(new GhCli(seams.Runner, seams.WorkingDirectory)),
            seams.Clock,
            seams.Output)
            .RunAsync(arguments, ct);
}
