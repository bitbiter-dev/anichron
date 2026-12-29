namespace Anichron.Tools.Land;

/// <summary>The GitHub calls landing makes. Each throws <see cref="GitHubException"/> when the call fails.</summary>
internal interface IGitHub
{
    /// <summary>The open PRs from this repository's own <paramref name="branch"/>, whatever they merge into; never a fork's.</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="ct">Stops the call.</param>
    Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct);

    Task<string> BodyAsync(int number, CancellationToken ct);

    Task<string> TitleAsync(int number, CancellationToken ct);

    Task<PullRequestView> ViewAsync(int number, CancellationToken ct);

    Task MarkReadyAsync(int number, CancellationToken ct);

    Task MarkDraftAsync(int number, CancellationToken ct);

    /// <summary>The times of the PR's <c>ready_for_review</c> events, oldest first.</summary>
    /// <param name="number">The PR.</param>
    /// <param name="ct">Stops the call.</param>
    Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct);

    /// <summary>The <c>pull_request</c> runs of <paramref name="workflow"/> on <paramref name="sha"/>.</summary>
    /// <param name="workflow">The workflow file name.</param>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">Stops the call.</param>
    Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct);

    Task<WorkflowRun> RunAsync(long id, CancellationToken ct);

    /// <summary>Asks GitHub to cancel a run, which ends some time later. A run that has ended is refused.</summary>
    /// <param name="id">The run.</param>
    /// <param name="ct">Stops the call.</param>
    Task CancelRunAsync(long id, CancellationToken ct);

    /// <summary>Every check master requires of the PR; one that has not reported yet is pending.</summary>
    /// <param name="number">The PR.</param>
    /// <param name="ct">Stops the call.</param>
    Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct);

    Task MergeAsync(int number, string sha, CancellationToken ct);
}

internal sealed record OpenPullRequest(int Number, bool IsDraft, string BaseRefName);

internal sealed record PullRequestView(string State, bool IsDraft, string HeadRefOid, string MergeStateStatus);

internal sealed record WorkflowRunSummary(long DatabaseId, string Status, DateTimeOffset CreatedAt);

internal sealed record WorkflowRun(
    string Status, string? Conclusion, string Url, DateTimeOffset CreatedAt, IReadOnlyList<WorkflowJob> Jobs);

internal sealed record WorkflowJob(string Name, string Status, string? Conclusion);

internal sealed record RequiredCheck(string Name, string Bucket);
