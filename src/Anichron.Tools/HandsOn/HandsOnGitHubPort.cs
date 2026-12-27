using static Anichron.Tools.GhCli;

namespace Anichron.Tools.HandsOn;

/// <summary><see cref="IHandsOnGitHub"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class HandsOnGitHubPort(GhCli gh) : IHandsOnGitHub
{
    public async Task<FindingIssue> IssueAsync(int number, CancellationToken ct)
    {
        var issue = await gh.JsonAsync<IssueJson>(
            ["issue", "view", Argument(number), "--json", "title,state,stateReason,closedByPullRequestsReferences"], CamelCase, ct);
        var fixes = new List<string>();
        foreach (var pull in issue.ClosedByPullRequestsReferences)
        {
            if ((await gh.JsonAsync<PullRequestJson>(["pr", "view", pull.Url, "--json", "mergeCommit"], CamelCase, ct)).MergeCommit is { } merge)
                fixes.Add(merge.Oid);
        }

        return new FindingIssue(number, issue.Title, StateOf(issue), fixes);
    }

    private static FindingIssueState StateOf(IssueJson issue) => issue switch
    {
        { State: "OPEN" } => FindingIssueState.Open,
        { StateReason: "NOT_PLANNED" } => FindingIssueState.NotPlanned,
        _ => FindingIssueState.Closed,
    };

    private sealed record IssueJson(string Title, string State, string? StateReason, List<PullReference> ClosedByPullRequestsReferences);

    private sealed record PullReference(string Url);

    private sealed record PullRequestJson(CommitJson? MergeCommit);

    private sealed record CommitJson(string Oid);
}
