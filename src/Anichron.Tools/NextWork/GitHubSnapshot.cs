namespace Anichron.Tools.NextWork;

/// <summary>Reads the report's <see cref="Snapshot"/>.</summary>
/// <param name="gitHub">The open issues, milestones and PRs.</param>
/// <param name="git">The checkout's worktrees.</param>
/// <param name="scripts">The label scripts.</param>
internal sealed class GitHubSnapshot(IIssueTracker gitHub, IWorktrees git, ILabelScripts scripts)
{
    /// <summary>How many issues are checked at once: well below the 100 requests GitHub allows at a time.</summary>
    internal const int ChecksAtOnce = 16;

    public async Task<Snapshot> ReadAsync(CancellationToken ct)
    {
        var states = scripts.StateLabelsAsync(ct);
        var issues = gitHub.OpenIssuesAsync(ct);
        var milestones = gitHub.OpenMilestonesAsync(ct);
        var pullRequests = gitHub.AllOpenPullRequestsAsync(ct);
        var worktrees = git.WorktreeBranchesAsync(ct);
        await Task.WhenAll(states, issues, milestones, pullRequests, worktrees);

        using var slots = new SemaphoreSlim(ChecksAtOnce);
        var ready = await Task.WhenAll((await issues).Select(issue => IsReadyAsync(issue, slots, ct)));

        return new Snapshot(
            await issues,
            await milestones,
            await pullRequests,
            await worktrees,
            await states,
            (await issues).Zip(ready).Where(check => check.Second).Select(check => check.First.Number).ToHashSet());
    }

    private async Task<bool> IsReadyAsync(OpenIssue issue, SemaphoreSlim slots, CancellationToken ct)
    {
        await slots.WaitAsync(ct);
        try
        {
            var text = new IssueText(issue.Number, issue.Url, issue.Author, issue.Body, issue.Labels, [.. issue.Comments.Select(comment => comment.Body)]);
            return (await scripts.MissingPartsAsync(text, ct)).Count == 0;
        }
        finally
        {
            slots.Release();
        }
    }
}
