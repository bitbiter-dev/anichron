namespace Anichron.Tools.NextWork;

/// <summary>Reads the report's <see cref="Snapshot"/>.</summary>
/// <param name="gitHub">The open issues, milestones and PRs.</param>
/// <param name="git">The checkout's worktrees.</param>
/// <param name="scripts">The label scripts.</param>
internal sealed class GitHubSnapshot(IIssueTracker gitHub, IWorktrees git, ILabelScripts scripts)
{
    public async Task<Snapshot> ReadAsync(CancellationToken ct)
    {
        var states = await scripts.StateLabelsAsync(ct);
        var issues = await gitHub.OpenIssuesAsync(ct);
        var milestones = await gitHub.OpenMilestonesAsync(ct);
        var pullRequests = await gitHub.AllOpenPullRequestsAsync(ct);
        var worktrees = await git.WorktreeBranchesAsync(ct);
        var ready = new HashSet<int>();
        foreach (var issue in issues)
        {
            var text = new IssueText(issue.Number, issue.Url, issue.Author, issue.Body, issue.Labels, [.. issue.Comments.Select(comment => comment.Body)]);
            if ((await scripts.MissingPartsAsync(text, ct)).Count == 0)
                ready.Add(issue.Number);
        }

        return new Snapshot(issues, milestones, pullRequests, worktrees, states, ready);
    }
}
