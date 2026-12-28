using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>What shows that someone is on an issue: an open PR, a worktree, an assignee.</summary>
internal static partial class Work
{
    /// <summary>What shows it, by issue number. A worktree on an open PR's branch is left to the PR.</summary>
    /// <param name="snapshot">What the report is read from.</param>
    public static ILookup<int, string> InProgress(Snapshot snapshot)
        => snapshot.PullRequests
            .SelectMany(pr => pr.ClosingIssues.Concat(TitleIssues(pr.Title)).Concat(BranchIssues(pr.HeadRefName))
                .Select(number => (Number: number, Sign: $"PR #{pr.Number}")))
            .Concat(snapshot.WorktreeBranches.Except(snapshot.PullRequests.Select(pr => pr.HeadRefName))
                .SelectMany(branch => BranchIssues(branch).Select(number => (Number: number, Sign: $"worktree {branch}"))))
            .Concat(snapshot.Issues.SelectMany(issue => issue.Assignees.Select(login => (issue.Number, Sign: $"assigned to {login}"))))
            .Distinct()
            .ToLookup(found => found.Number, found => found.Sign);

    /// <summary>
    /// The issues a branch names: each run of numbers and dashes at its start or after a <c>/</c>, a leading date
    /// (<c>YYYY-MM-DD-</c>) left out.
    /// </summary>
    /// <param name="branch">The branch's name.</param>
    public static IEnumerable<int> BranchIssues(string branch)
        => BranchNumbers().Matches(branch)
            .SelectMany(match => Date().Replace(match.Groups[1].Value, "", 1).Split('-', StringSplitOptions.RemoveEmptyEntries))
            .SelectMany(Number);

    private static IEnumerable<int> TitleIssues(string title)
        => TitleNumbers().Match(title).Groups["n"].Captures.SelectMany(capture => Number(capture.Value));

    private static IEnumerable<int> Number(string digits)
        => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? [number] : [];

    [GeneratedRegex(@"(?:^|/)((?:[0-9]+-)+)")]
    private static partial Regex BranchNumbers();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}-")]
    private static partial Regex Date();

    [GeneratedRegex(@"\(#(?<n>[0-9]+)(?:, #(?<n>[0-9]+))*\)$")]
    private static partial Regex TitleNumbers();
}
