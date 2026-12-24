namespace Anichron.Tools.MarkReady;

/// <summary>The issue being marked ready, and the bot's runs on it.</summary>
internal interface IIssues
{
    /// <summary>The issue as it is now.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="ct">A signal.</param>
    Task<IssueView> ViewAsync(int number, CancellationToken ct);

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
/// <param name="Title">Its title.</param>
/// <param name="Text">What the readiness check reads.</param>
internal sealed record IssueView(string Title, IssueText Text);

/// <summary>A run of the bot.</summary>
/// <param name="DisplayTitle">The title of the issue it ran on.</param>
/// <param name="Status">Its status: <c>completed</c> once it has finished.</param>
internal sealed record ReadinessRun(string DisplayTitle, string Status);
