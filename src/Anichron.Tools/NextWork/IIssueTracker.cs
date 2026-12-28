namespace Anichron.Tools.NextWork;

/// <summary>The GitHub reads the report makes. Each throws <see cref="GitHubException"/> when it fails.</summary>
internal interface IIssueTracker
{
    /// <summary>Every open issue, every label, assignee, blocker and sub-issue read, and every comment the owner's account wrote.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct);

    Task<IReadOnlyList<OpenMilestone>> OpenMilestonesAsync(CancellationToken ct);

    /// <summary>Every open PR from this repository's own branches.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct);
}
