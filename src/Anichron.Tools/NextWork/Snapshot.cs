namespace Anichron.Tools.NextWork;

internal sealed record IssueComment(string Body, DateTimeOffset CreatedAt);

/// <summary>An open issue as GitHub reports it, every label and sub-issue read, and every comment the owner's account wrote.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Url">Its link.</param>
/// <param name="Title">Its title.</param>
/// <param name="Body">Its body.</param>
/// <param name="Author">Its author's login, an app's as <see cref="GhCli.AppLogin"/> gives it, or <c>null</c> for a deleted account.</param>
/// <param name="Labels">Its labels, in GitHub's order.</param>
/// <param name="Milestone">Its milestone's title.</param>
/// <param name="Assignees">Its assignees' logins.</param>
/// <param name="BlockedBy">How many issues block it.</param>
/// <param name="Blocking">How many issues it blocks.</param>
/// <param name="Parent">Its parent's number.</param>
/// <param name="OpenChildren">Its open sub-issues' numbers.</param>
/// <param name="Comments">The comments the repository owner's account wrote, oldest first.</param>
internal sealed record OpenIssue(
    int Number,
    string Url,
    string Title,
    string Body,
    string? Author,
    IReadOnlyList<string> Labels,
    string? Milestone,
    IReadOnlyList<string> Assignees,
    int BlockedBy,
    int Blocking,
    int? Parent,
    IReadOnlyList<int> OpenChildren,
    IReadOnlyList<IssueComment> Comments);

internal sealed record OpenMilestone(string Title, string? Description);

internal sealed record PullRequestRef(int Number, string Title, string HeadRefName, IReadOnlyList<int> ClosingIssues);

/// <summary>Everything the report is built from.</summary>
/// <param name="Issues">The open issues.</param>
/// <param name="Milestones">The open milestones.</param>
/// <param name="PullRequests">The open PRs from this repository's own branches.</param>
/// <param name="WorktreeBranches">The branches checked out in this repository's worktrees.</param>
/// <param name="StateLabels">The state labels, as <c>scripts/state-labels.sh</c> lists them.</param>
/// <param name="PassReadiness">The issues <c>scripts/issue-readiness.sh</c> passes.</param>
internal sealed record Snapshot(
    IReadOnlyList<OpenIssue> Issues,
    IReadOnlyList<OpenMilestone> Milestones,
    IReadOnlyList<PullRequestRef> PullRequests,
    IReadOnlyList<string> WorktreeBranches,
    IReadOnlyList<string> StateLabels,
    IReadOnlySet<int> PassReadiness);

/// <summary>The report's filters; an empty list keeps everything.</summary>
/// <param name="Releases">Release labels to keep.</param>
/// <param name="Milestones">Milestone titles to keep.</param>
/// <param name="Tables">Tables to print.</param>
internal sealed record Filters(IReadOnlyList<string> Releases, IReadOnlyList<string> Milestones, IReadOnlyList<string> Tables)
{
    public static Filters None => new([], [], []);
}
