using System.Text.Json.Nodes;

namespace Anichron.Tools.NextWork;

/// <summary><see cref="IIssueTracker"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class IssueTrackerPort(GhCli gh) : IIssueTracker
{
    private const string issueQuery =
        "query($owner: String!, $repo: String!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
        + "issues(states: OPEN, first: 50, after: $endCursor) { pageInfo { hasNextPage endCursor } nodes { "
        + "number title body author { login } milestone { title } issueDependenciesSummary { blockedBy blocking } parent { number } "
        + "labels(first: 100) { pageInfo { hasNextPage } nodes { name } } "
        + "assignees(first: 100) { pageInfo { hasNextPage } nodes { login } } "
        + "subIssues(first: 100) { pageInfo { hasNextPage } nodes { number state } } "
        + "comments(first: 100) { pageInfo { hasNextPage } nodes { body createdAt } } } } } }";

    private static (string Name, string Fields)[] Connections
        => [("labels", "name"), ("assignees", "login"), ("subIssues", "number state"), ("comments", "body createdAt")];

    public Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct)
        => gh.PagesAsync<IReadOnlyList<OpenIssue>>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-f", $"query={issueQuery}"],
            async pages =>
            {
                var issues = new List<OpenIssue>();
                foreach (var node in pages.SelectMany(page => page["data"]!["repository"]!["issues"]!["nodes"]!.AsArray()))
                {
                    foreach (var (name, fields) in Connections.Where(c => (bool)node![c.Name]!["pageInfo"]!["hasNextPage"]!))
                        node![name]!["nodes"] = await ConnectionAsync((int)node["number"]!, name, fields, ct);
                    issues.Add(ToIssue(node!));
                }

                return issues;
            },
            ct);

    public Task<IReadOnlyList<OpenMilestone>> OpenMilestonesAsync(CancellationToken ct)
        => gh.PagesAsync<IReadOnlyList<OpenMilestone>>(
            ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"],
            pages => [.. pages
                .SelectMany(page => page.AsArray())
                .Select(m => new OpenMilestone((string)m!["title"]!, (string?)m["description"]))],
            ct);

    public Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct)
        => gh.PagesAsync<IReadOnlyList<PullRequestRef>>(
            ["pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,closingIssuesReferences"],
            pages => [.. pages
                .SelectMany(page => page.AsArray())
                .Select(pr => new PullRequestRef(
                    (int)pr!["number"]!,
                    (string)pr["title"]!,
                    (string)pr["headRefName"]!,
                    [.. pr["closingIssuesReferences"]!.AsArray().Select(i => (int)i!["number"]!)]))],
            ct);

    private Task<JsonArray> ConnectionAsync(int number, string name, string fields, CancellationToken ct)
    {
        var query = "query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
            + $"issue(number: $number) {{ {name}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}";
        return gh.PagesAsync<JsonArray>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-F", $"number={number}", "-f", $"query={query}"],
            pages => [.. pages.SelectMany(page => page["data"]!["repository"]!["issue"]![name]!["nodes"]!.AsArray()).Select(n => n!.DeepClone())],
            ct);
    }

    private static OpenIssue ToIssue(JsonNode node) => new(
        (int)node["number"]!,
        (string)node["title"]!,
        (string)node["body"]!,
        (string?)node["author"]?["login"],
        [.. Nodes(node, "labels").Select(n => (string)n["name"]!)],
        (string?)node["milestone"]?["title"],
        [.. Nodes(node, "assignees").Select(n => (string)n["login"]!)],
        (int)node["issueDependenciesSummary"]!["blockedBy"]!,
        (int)node["issueDependenciesSummary"]!["blocking"]!,
        (int?)node["parent"]?["number"],
        [.. Nodes(node, "subIssues").Where(n => (string?)n["state"] == "OPEN").Select(n => (int)n["number"]!)],
        [.. Nodes(node, "comments").Select(n => new IssueComment((string)n["body"]!, n["createdAt"]!.GetValue<DateTimeOffset>()))]);

    private static IEnumerable<JsonNode> Nodes(JsonNode issue, string connection)
        => issue[connection]!["nodes"]!.AsArray().Select(n => n!);
}
