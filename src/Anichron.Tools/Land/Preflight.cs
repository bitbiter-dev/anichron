namespace Anichron.Tools.Land;

internal static class Preflight
{
    /// <summary>The branch to land; refuses a detached HEAD, master and a dirty worktree.</summary>
    /// <param name="git">The worktree.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, exit code 2.</exception>
    public static async Task<string> BranchAsync(IGit git, CancellationToken ct)
    {
        var branch = await git.BranchAsync(ct) ?? throw new ToolStopException("not on a branch", 2);
        if (branch == "master")
            throw new ToolStopException("refusing to land master", 2);
        return !await git.IsDirtyAsync([], ct)
            ? branch
            : throw new ToolStopException("the worktree has uncommitted or untracked files; commit them first", 2);
    }

    /// <summary>Refuses a branch whose open PRs are not the one to land, or whose PR breaks the PR shape or raises a bundle limit unexplained.</summary>
    /// <param name="gitHub">GitHub.</param>
    /// <param name="git">The worktree.</param>
    /// <param name="branch">The branch to land.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, exit code 2, or GitHub or git failed, 1.</exception>
    public static async Task PullRequestAsync(IGitHub gitHub, IGit git, string branch, CancellationToken ct)
    {
        var open = await gitHub.OpenPullRequestsAsync(branch, ct);
        if (OpenRefusal(branch, open) is { } refused)
            throw new ToolStopException(refused, 2);
        if (open is not [var pr])
            return;
        var body = await gitHub.BodyAsync(pr.Number, ct);
        var refusal = PullRequestShape.Refusal(await gitHub.TitleAsync(pr.Number, ct), body)
            ?? PullRequestShape.BundleRefusal(
                await git.ShowAsync("origin/master", PullRequestShape.SizeLimit, ct), await git.ShowAsync("HEAD", PullRequestShape.SizeLimit, ct), body);
        if (refusal is not null)
            throw new ToolStopException($"not landing PR #{pr.Number}: {refusal} (.claude/docs/definition-of-done.md, \"PR shape\")", 2);
    }

    /// <summary>Why <paramref name="branch"/>'s open PRs leave none to land, or <c>null</c> when there is one into master, or none yet.</summary>
    /// <param name="branch">The branch to land.</param>
    /// <param name="open">Its open PRs.</param>
    public static string? OpenRefusal(string branch, IReadOnlyList<OpenPullRequest> open) => open switch
    {
        [] or [{ BaseRefName: "master" }] => null,
        [var pr] => $"PR #{pr.Number} goes into {pr.BaseRefName}, not master",
        _ => $"{branch} has more than one open PR ({string.Join(", ", open.Select(pr => $"#{pr.Number}"))}): close all but the one to land",
    };
}
