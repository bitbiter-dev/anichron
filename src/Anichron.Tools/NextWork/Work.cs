using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>What shows that someone is on an issue: an open PR, a worktree, an assignee.</summary>
internal static partial class Work
{
    /// <summary>The issues someone is on.</summary>
    /// <param name="snapshot">The open issues, PRs and worktrees.</param>
    public static IReadOnlySet<int> InProgress(Snapshot snapshot)
        => snapshot.PullRequests
            .SelectMany(pr => pr.ClosingIssues.Concat(TitleIssues(pr.Title)).Concat(BranchIssues(pr.HeadRefName)))
            .Concat(snapshot.WorktreeBranches.SelectMany(BranchIssues))
            .Concat(snapshot.Issues.Where(issue => issue.Assignees.Count > 0).Select(issue => issue.Number))
            .ToHashSet();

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
