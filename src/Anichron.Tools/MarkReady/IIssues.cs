namespace Anichron.Tools.MarkReady;

/// <summary>The issue being marked ready, and the bot's runs on it.</summary>
internal interface IIssues
{
    /// <summary>The issue as it is now.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="ct">A signal.</param>
    Task<IssueView> ViewAsync(int number, CancellationToken ct);

    /// <summary>Whether the repository has <paramref name="label"/>, in any case, as GitHub matches one.</summary>
    /// <param name="label">The label.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> LabelExistsAsync(string label, CancellationToken ct);

    /// <summary>Adds <paramref name="add"/> and removes <paramref name="remove"/> in one edit.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="add">The labels added.</param>
    /// <param name="remove">The labels removed.</param>
    /// <param name="ct">A signal.</param>
    Task EditLabelsAsync(int number, IReadOnlyList<string> add, IReadOnlyList<string> remove, CancellationToken ct);

    /// <summary>When <paramref name="label"/> was put on the issue, oldest first.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="label">The label.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<DateTimeOffset>> LabelledAsync(int number, string label, CancellationToken ct);

    /// <summary>The runs of <c>issue-readiness.yml</c> created at or after <paramref name="since"/>, on any issue.</summary>
    /// <param name="since">The earliest.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<ReadinessRun>> ReadinessRunsAsync(DateTimeOffset since, CancellationToken ct);
}

/// <summary>An issue.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Url">Its link.</param>
/// <param name="Author">The login of who opened it, an app's as <see cref="GhCli.AppLogin"/> gives it, or <c>null</c> for a deleted account.</param>
/// <param name="Title">Its title.</param>
/// <param name="Body">Its body.</param>
/// <param name="Labels">Its label names.</param>
/// <param name="Comments">Its comments, oldest first.</param>
internal sealed record IssueView(
    int Number, string Url, string? Author, string Title, string Body, IReadOnlyList<string> Labels, IReadOnlyList<IssueViewComment> Comments)
{
    /// <summary>What the readiness check reads of it.</summary>
    public IssueText Text() => new(Number, Url, Author, Body, Labels, [.. Comments.Where(comment => comment.ByOwner).Select(comment => comment.Body)]);
}

/// <summary>A comment on an issue.</summary>
/// <param name="Author">Its author's login, or <c>null</c> for a deleted account.</param>
/// <param name="ByOwner">Whether the repository owner's account wrote it.</param>
/// <param name="Body">Its body.</param>
internal sealed record IssueViewComment(string? Author, bool ByOwner, string Body);

/// <summary>A run of the bot.</summary>
/// <param name="DisplayTitle">The title of the issue it ran on.</param>
/// <param name="Status">Its status: <c>completed</c> once it has finished.</param>
/// <param name="Conclusion">How it finished: <c>success</c>, <c>skipped</c> when the issue was not ready, …; <c>null</c> until then.</param>
internal sealed record ReadinessRun(string DisplayTitle, string Status, string? Conclusion);
