namespace Anichron.Tools.Land;

/// <summary>The GitHub calls landing makes. Each throws <see cref="GitHubException"/> when the call fails.</summary>
internal interface IGitHub
{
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

    /// <summary>The PR's required checks; empty while none is reported.</summary>
    /// <param name="number">The PR.</param>
    /// <param name="ct">Stops the call.</param>
    Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct);

    Task MergeAsync(int number, string sha, CancellationToken ct);
}

internal sealed record OpenPullRequest(int Number, bool IsDraft);

internal sealed record PullRequestView(
    string State, bool IsDraft, string HeadRefOid, string MergeStateStatus, IReadOnlyList<CheckRun> StatusCheckRollup);

internal sealed record CheckRun(string? Name, string? Status, string? Conclusion, DateTimeOffset? CompletedAt);

internal sealed record WorkflowRunSummary(long DatabaseId, DateTimeOffset CreatedAt);

internal sealed record WorkflowRun(
    string Status, string? Conclusion, string Url, DateTimeOffset CreatedAt, IReadOnlyList<WorkflowJob> Jobs);

internal sealed record WorkflowJob(string Name, string Status, string? Conclusion);

internal sealed record RequiredCheck(string Name, string Bucket);

/// <summary>A failed <c>gh</c> call.</summary>
/// <param name="command">Its first two arguments, as messages name it.</param>
/// <param name="message">What <c>gh</c> printed.</param>
/// <param name="unreachable">Whether GitHub could not be reached or answered with a 5xx.</param>
public sealed class GitHubException(string command, string message, bool unreachable) : Exception(message)
{
    public string Command { get; } = command;

    public bool Unreachable { get; } = unreachable;
}
