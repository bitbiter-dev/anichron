using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>What shows that someone is on an issue: an open PR, a worktree, an assignee.</summary>
internal static partial class Work
{
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> InProgress(Snapshot snapshot)
    {
        var claims = snapshot.PullRequests
            .Select(pr => (Evidence: $"PR #{pr.Number}", Issues: pr.ClosingIssues.Concat(TitleIssues(pr.Title)).Concat(BranchIssues(pr.HeadRefName))))
            .Concat(snapshot.WorktreeBranches.Select(branch => (Evidence: $"worktree {branch}", Issues: BranchIssues(branch))))
            .ToList();
        return snapshot.Issues.ToDictionary(
            issue => issue.Number,
            issue => (IReadOnlyList<string>)
            [
                .. claims.Where(claim => claim.Issues.Contains(issue.Number)).Select(claim => claim.Evidence)
                    .Distinct().Order(StringComparer.Ordinal),
                .. issue.Assignees.Select(login => $"assignee {login}"),
            ]);
    }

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
