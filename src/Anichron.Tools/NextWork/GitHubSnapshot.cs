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
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var checks = await Task.WhenAll((await issues).Select(async issue => (issue.Number, Passes: await PassesAsync(issue, slots, stop))));

        return new Snapshot(
            await issues,
            await milestones,
            await pullRequests,
            await worktrees,
            await states,
            checks.Where(check => check.Passes).Select(check => check.Number).ToHashSet());
    }

    /// <summary>Whether <paramref name="issue"/> carries every part. A check that fails stops the others, so none asks a failing GitHub again.</summary>
    /// <param name="issue">The issue.</param>
    /// <param name="slots">The checks that may run at once.</param>
    /// <param name="stop">Stops every check.</param>
    private async Task<bool> PassesAsync(OpenIssue issue, SemaphoreSlim slots, CancellationTokenSource stop)
    {
        await slots.WaitAsync(stop.Token);
        try
        {
            stop.Token.ThrowIfCancellationRequested();
            var text = new IssueText(issue.Number, issue.Url, issue.Author, issue.Body, issue.Labels, [.. issue.Comments.Select(comment => comment.Body)]);
            return (await scripts.MissingPartsAsync(text, stop.Token)).Count == 0;
        }
        catch
        {
            await stop.CancelAsync();
            throw;
        }
        finally
        {
            slots.Release();
        }
    }
}
