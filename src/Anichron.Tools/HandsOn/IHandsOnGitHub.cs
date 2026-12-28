namespace Anichron.Tools.HandsOn;

/// <summary>An issue a finding became.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Title">Its title.</param>
/// <param name="State">Whether it is open, and how it was closed.</param>
/// <param name="Fixes">The merge commits of the merged pull requests that closed it.</param>
internal sealed record FindingIssue(int Number, string Title, FindingIssueState State, IReadOnlyList<string> Fixes);

internal enum FindingIssueState
{
    Open = 0,
    Closed = 1,
    NotPlanned = 2,
}

/// <summary>The GitHub calls that tell what became of a finding's issue.</summary>
internal interface IHandsOnGitHub
{
    /// <summary>An issue, with what closed it.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">GitHub could not say.</exception>
    Task<FindingIssue> IssueAsync(int number, CancellationToken ct);
}
