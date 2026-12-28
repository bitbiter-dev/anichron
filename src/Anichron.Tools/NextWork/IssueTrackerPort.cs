using System.Text.Json.Serialization;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.NextWork;

/// <summary><see cref="IIssueTracker"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class IssueTrackerPort(GhCli gh) : IIssueTracker
{
    private const string commentFields = "body createdAt authorAssociation";

    private const string issueQuery =
        "query($owner: String!, $repo: String!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
        + "issues(states: OPEN, first: 50, after: $endCursor) { pageInfo { hasNextPage endCursor } nodes { "
        + "number url title body author { __typename login } milestone { title } parent { number } "
        + "labels(first: 100) { pageInfo { hasNextPage } nodes { name } } "
        + "assignees(first: 100) { pageInfo { hasNextPage } nodes { login } } "
        + "blockedBy(first: 100) { pageInfo { hasNextPage } nodes { number state } } "
        + "subIssues(first: 100) { pageInfo { hasNextPage } nodes { number state } } "
        + "comments(first: 100) { pageInfo { hasNextPage } nodes { " + commentFields + " } } } } } }";

    public async Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct)
    {
        var pages = await gh.PagesAsync<IssuesAnswer>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-f", $"query={issueQuery}"], CamelCase, ct);
        var issues = new List<OpenIssue>();
        foreach (var issue in pages.SelectMany(page => page.Data.Repository.Issues.Nodes))
        {
            var labels = await AllNodesAsync(issue.Number, "labels", "name", issue.Labels, ct);
            var assignees = await AllNodesAsync(issue.Number, "assignees", "login", issue.Assignees, ct);
            var blockers = await AllNodesAsync(issue.Number, "blockedBy", "number state", issue.BlockedBy, ct);
            var subIssues = await AllNodesAsync(issue.Number, "subIssues", "number state", issue.SubIssues, ct);
            var comments = await AllNodesAsync(issue.Number, "comments", commentFields, issue.Comments, ct);
            issues.Add(new OpenIssue(
                issue.Number,
                issue.Url,
                issue.Title,
                issue.Body,
                issue.Author is { Typename: "Bot" } app ? AppLogin(app.Login) : issue.Author?.Login,
                [.. labels.Select(label => label.Name)],
                issue.Milestone?.Title,
                [.. assignees.Select(assignee => assignee.Login)],
                OpenNumbers(blockers),
                issue.Parent?.Number,
                OpenNumbers(subIssues),
                [.. comments.Where(comment => CountedWords.OfComment(comment.AuthorAssociation)).Select(comment => new IssueComment(comment.Body, comment.CreatedAt))]));
        }

        return issues;
    }

    public async Task<IReadOnlyList<OpenMilestone>> OpenMilestonesAsync(CancellationToken ct)
        => [.. (await gh.PagesAsync<List<OpenMilestone>>(
            ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"], SnakeCase, ct)).SelectMany(page => page)];

    public async Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct)
    {
        var pullRequests = await gh.JsonAsync<List<PullRequestRefJson>>(
            ["pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,isCrossRepository,closingIssuesReferences"], CamelCase, ct);
        return [.. pullRequests.Where(pr => !pr.IsCrossRepository).Select(pr => new PullRequestRef(
            pr.Number, pr.Title, pr.HeadRefName, [.. pr.ClosingIssuesReferences.Select(issue => issue.Number)]))];
    }

    private static IReadOnlyList<int> OpenNumbers(IEnumerable<LinkedIssueNode> issues)
        => [.. issues.Where(issue => issue.State == "OPEN").Select(issue => issue.Number)];

    private async Task<IReadOnlyList<T>> AllNodesAsync<T>(
        int number, string name, string fields, Connection<T> firstPage, CancellationToken ct)
    {
        if (!firstPage.PageInfo.HasNextPage)
            return firstPage.Nodes;
        var query = "query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
            + $"issue(number: $number) {{ {name}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}";
        var pages = await gh.PagesAsync<IssueAnswer<T>>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-F", $"number={number}", "-f", $"query={query}"],
            CamelCase,
            ct);
        return [.. pages.SelectMany(page => page.Data.Repository.Issue.Values).SelectMany(connection => connection.Nodes)];
    }

    private sealed record AuthorJson([property: JsonPropertyName("__typename")] string Typename, string Login);

    private sealed record AssigneeNode(string Login);

    private sealed record IssueReference(int Number);

    private sealed record PullRequestRefJson(int Number, string Title, string HeadRefName, bool IsCrossRepository, List<IssueReference> ClosingIssuesReferences);

    private sealed record IssuesAnswer(IssuesData Data);

    private sealed record IssuesData(IssuesRepository Repository);

    private sealed record IssuesRepository(Connection<IssueNode> Issues);

    private sealed record IssueAnswer<T>(IssueData<T> Data);

    private sealed record IssueData<T>(IssueRepository<T> Repository);

    private sealed record IssueRepository<T>(Dictionary<string, Connection<T>> Issue);

    private sealed record Connection<T>(PageInfo PageInfo, List<T> Nodes);

    private sealed record PageInfo(bool HasNextPage);

    private sealed record IssueNode(
        int Number,
        string Url,
        string Title,
        string Body,
        AuthorJson? Author,
        MilestoneNode? Milestone,
        IssueReference? Parent,
        Connection<LabelNode> Labels,
        Connection<AssigneeNode> Assignees,
        Connection<LinkedIssueNode> BlockedBy,
        Connection<LinkedIssueNode> SubIssues,
        Connection<CommentNode> Comments);

    private sealed record CommentNode(string Body, DateTimeOffset CreatedAt, string AuthorAssociation);

    private sealed record MilestoneNode(string Title);

    private sealed record LabelNode(string Name);

    private sealed record LinkedIssueNode(int Number, string State);
}
