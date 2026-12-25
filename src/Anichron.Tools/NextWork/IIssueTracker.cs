namespace Anichron.Tools.NextWork;

/// <summary>The GitHub reads the report makes. Each throws <see cref="GitHubException"/> when it fails.</summary>
internal interface IIssueTracker
{
    /// <summary>Every open issue, every label, assignee, sub-issue and comment of the owner's account read.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct);

    Task<IReadOnlyList<OpenMilestone>> OpenMilestonesAsync(CancellationToken ct);

    Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct);
}
