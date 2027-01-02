using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>What shows that someone is on an issue: an open PR, a worktree, an assignee.</summary>
internal static partial class Work
{
    /// <summary>What shows it, by issue number. A worktree on an open PR's branch is left to the PR.</summary>
    /// <param name="snapshot">What the report is read from.</param>
    public static ILookup<int, string> InProgress(Snapshot snapshot)
        => snapshot.PullRequests
            .SelectMany(pr => pr.ClosingIssues.Concat(TitleIssues(pr.Title)).Concat(IssueNumbers.OfBranch(pr.HeadRefName))
                .Select(number => (Number: number, Sign: $"PR #{pr.Number}")))
            .Concat(snapshot.WorktreeBranches.Except(snapshot.PullRequests.Select(pr => pr.HeadRefName))
                .SelectMany(branch => IssueNumbers.OfBranch(branch).Select(number => (Number: number, Sign: $"worktree {branch}"))))
            .Concat(snapshot.Issues.SelectMany(issue => issue.Assignees.Select(login => (issue.Number, Sign: $"assigned to {login}"))))
            .Distinct()
            .ToLookup(found => found.Number, found => found.Sign);

    private static IEnumerable<int> TitleIssues(string title)
        => TitleNumbers().Match(title).Groups["n"].Captures.SelectMany(capture => IssueNumbers.Read(capture.Value));

    [GeneratedRegex(@"\(#(?<n>[0-9]+)(?:, #(?<n>[0-9]+))*\)$")]
    private static partial Regex TitleNumbers();
}
