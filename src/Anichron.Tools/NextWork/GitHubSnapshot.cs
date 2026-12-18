using Anichron.Tools.Processes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.NextWork;

/// <summary>Reads the report's <see cref="Snapshot"/> through <c>gh</c>, <c>git</c> and the label scripts.</summary>
/// <param name="runner">Runs them.</param>
/// <param name="root">The checkout's root.</param>
internal sealed class GitHubSnapshot(IProcessRunner runner, string root)
{
    private const string issueQuery =
        "query($owner: String!, $repo: String!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
        + "issues(states: OPEN, first: 50, after: $endCursor) { pageInfo { hasNextPage endCursor } nodes { "
        + "number title body author { login } milestone { title } issueDependenciesSummary { blockedBy blocking } parent { number } "
        + "labels(first: 100) { pageInfo { hasNextPage } nodes { name } } "
        + "assignees(first: 100) { pageInfo { hasNextPage } nodes { login } } "
        + "subIssues(first: 100) { pageInfo { hasNextPage } nodes { number state } } "
        + "comments(first: 100) { pageInfo { hasNextPage } nodes { body createdAt } } } } } }";

    private static readonly (string Name, string Fields)[] connections =
        [("labels", "name"), ("assignees", "login"), ("subIssues", "number state"), ("comments", "body createdAt")];

    public async Task<Snapshot> ReadAsync(CancellationToken ct)
    {
        var states = Lines(await RunAsync(Path.Combine(root, "scripts", "state-labels.sh"), [], ct));
        var issues = new List<OpenIssue>();
        foreach (var node in Values(await GhAsync(["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-f", $"query={issueQuery}"], ct))
            .SelectMany(page => page["data"]!["repository"]!["issues"]!["nodes"]!.AsArray()))
        {
            foreach (var (name, fields) in connections.Where(c => (bool)node![c.Name]!["pageInfo"]!["hasNextPage"]!))
                node![name]!["nodes"] = await ConnectionAsync((int)node["number"]!, name, fields, ct);
            issues.Add(Issue(node!));
        }

        var milestones = Values(await GhAsync(["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"], ct))
            .SelectMany(page => page.AsArray())
            .Select(m => new OpenMilestone((string)m!["title"]!, (string?)m["description"]))
            .ToList();
        var pullRequests = JsonNode.Parse(await GhAsync(
                ["pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,closingIssuesReferences"], ct))!
            .AsArray()
            .Select(pr => new PullRequestRef(
                (int)pr!["number"]!,
                (string)pr["title"]!,
                (string)pr["headRefName"]!,
                [.. pr["closingIssuesReferences"]!.AsArray().Select(i => (int)i!["number"]!)]))
            .ToList();
        var worktrees = Lines(await RunAsync("git", ["worktree", "list", "--porcelain"], ct))
            .Where(line => line.StartsWith("branch refs/heads/", StringComparison.Ordinal))
            .Select(line => line["branch refs/heads/".Length..])
            .ToList();
        var ready = new HashSet<int>();
        foreach (var issue in issues.Where(i => i.Labels.Contains("ready-for-agent")))
        {
            if (await PassesReadinessAsync(issue, ct))
                ready.Add(issue.Number);
        }

        return new Snapshot(issues, milestones, pullRequests, worktrees, states, ready);
    }

    private async Task<JsonArray> ConnectionAsync(int number, string name, string fields, CancellationToken ct)
    {
        var query = "query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
            + $"issue(number: $number) {{ {name}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}";
        var pages = await GhAsync(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-F", $"number={number}", "-f", $"query={query}"], ct);
        return [.. Values(pages).SelectMany(page => page["data"]!["repository"]!["issue"]![name]!["nodes"]!.AsArray()).Select(n => n!.DeepClone())];
    }

    private static OpenIssue Issue(JsonNode node) => new(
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

    private async Task<bool> PassesReadinessAsync(OpenIssue issue, CancellationToken ct)
    {
        var input = new JsonObject
        {
            ["number"] = issue.Number,
            ["body"] = issue.Body,
            ["labels"] = new JsonArray([.. issue.Labels.Select(label => new JsonObject { ["name"] = label })]),
            ["comments"] = new JsonArray([.. issue.Comments.Select(comment => new JsonObject { ["body"] = comment.Body })]),
        };
        var result = await runner.RunAsync(
            Path.Combine(root, "scripts", "issue-readiness.sh"), [], root, input.ToJsonString(), ct);
        return result.ExitCode == 0;
    }

    private Task<string> GhAsync(IReadOnlyList<string> arguments, CancellationToken ct) => RunAsync("gh", arguments, ct);

    private async Task<string> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync(fileName, arguments, root, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new ToolStopException($"{fileName} failed: {result.StandardError.TrimEnd('\n')}");
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static List<JsonNode> Values(string pages)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(pages), new JsonReaderOptions { AllowMultipleValues = true });
        var values = new List<JsonNode>();
        while (reader.Read())
            values.Add(JsonNode.Parse(ref reader)!);
        return values;
    }
}
