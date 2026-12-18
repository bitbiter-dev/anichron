namespace Anichron.Tools.Land;

internal static class Preflight
{
    /// <summary>The branch to land; refuses a detached HEAD, master and a dirty worktree.</summary>
    /// <param name="git">The worktree.</param>
    /// <exception cref="LandStopException">A refusal, exit code 2.</exception>
    public static async Task<string> BranchAsync(IGit git)
    {
        var branch = await git.BranchAsync() ?? throw new LandStopException("not on a branch", 2);
        if (branch == "master")
            throw new LandStopException("refusing to land master", 2);
        return await git.IsCleanAsync()
            ? branch
            : throw new LandStopException("the worktree has uncommitted or untracked files; commit them first", 2);
    }

    /// <summary>Refuses a branch whose one open PR breaks the PR shape or raises a bundle limit unexplained.</summary>
    /// <param name="gitHub">GitHub.</param>
    /// <param name="git">The worktree.</param>
    /// <param name="branch">The branch to land.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="LandStopException">A refusal, exit code 2, or GitHub failed, 1.</exception>
    public static async Task PullRequestAsync(IGitHub gitHub, IGit git, string branch, CancellationToken ct)
    {
        try
        {
            if (await gitHub.OpenPullRequestsAsync(branch, ct) is not [var pr])
                return;
            var body = await gitHub.BodyAsync(pr.Number, ct);
            var refusal = PullRequestShape.Refusal(await gitHub.TitleAsync(pr.Number, ct), body)
                ?? PullRequestShape.BundleRefusal(
                    await git.ShowAsync("origin/master", PullRequestShape.SizeLimit), await git.ShowAsync("HEAD", PullRequestShape.SizeLimit), body);
            if (refusal is not null)
                throw new LandStopException($"not landing PR #{pr.Number}: {refusal} (.claude/docs/definition-of-done.md, \"PR shape\")", 2);
        }
        catch (GitHubException e)
        {
            throw new LandStopException($"gh {e.Command} failed: {e.Message}");
        }
    }
}
