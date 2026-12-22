using Anichron.Tools.Dod;
using Anichron.Tools.Land;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Anichron.Tools;

/// <summary>
/// Every GitHub call a tool makes, each tool through its own interface, through <c>gh</c> in
/// <paramref name="workingDirectory"/>'s repository. A call that fails, or answers what cannot be read, throws
/// <see cref="GitHubException"/>.
/// </summary>
/// <param name="runner">Starts <c>gh</c>.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
internal sealed partial class GhCli(IProcessRunner runner, string workingDirectory) : IGitHub, IDodGitHub, IActions, IIssueTracker
{
    private const string pullRequestFields = "state,isDraft,headRefOid,mergeStateStatus";
    private const string actions = "repos/{owner}/{repo}/actions";

    private const string issueQuery =
        "query($owner: String!, $repo: String!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
        + "issues(states: OPEN, first: 50, after: $endCursor) { pageInfo { hasNextPage endCursor } nodes { "
        + "number title body author { login } milestone { title } issueDependenciesSummary { blockedBy blocking } parent { number } "
        + "labels(first: 100) { pageInfo { hasNextPage } nodes { name } } "
        + "assignees(first: 100) { pageInfo { hasNextPage } nodes { login } } "
        + "subIssues(first: 100) { pageInfo { hasNextPage } nodes { number state } } "
        + "comments(first: 100) { pageInfo { hasNextPage } nodes { body createdAt } } } } } }";

    private static JsonSerializerOptions Web => new(JsonSerializerDefaults.Web);

    private static JsonSerializerOptions SnakeCase => new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static (string Name, string Fields)[] Connections
        => [("labels", "name"), ("assignees", "login"), ("subIssues", "number state"), ("comments", "body createdAt")];

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
        => await JsonAsync<List<OpenPullRequest>>(["pr", "list", "--head", branch, "--state", "open", "--json", "number,isDraft"], Web, ct);

    public async Task<string> BodyAsync(int number, CancellationToken ct)
        => (await JsonAsync<PullRequestBody>(["pr", "view", Text(number), "--json", "body"], Web, ct)).Body;

    public async Task<string> TitleAsync(int number, CancellationToken ct)
        => (await JsonAsync<PullRequestTitle>(["pr", "view", Text(number), "--json", "title"], Web, ct)).Title;

    public Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
        => JsonAsync<PullRequestView>(["pr", "view", Text(number), "--json", pullRequestFields], Web, ct);

    public Task MarkReadyAsync(int number, CancellationToken ct) => GhAsync(["pr", "ready", Text(number)], ct);

    public Task MarkDraftAsync(int number, CancellationToken ct) => GhAsync(["pr", "ready", Text(number), "--undo"], ct);

    public Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
        => PagesAsync<IReadOnlyList<DateTimeOffset>>(
            ["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Text(number)}/events"],
            pages => [.. pages
                .SelectMany(page => page.Deserialize<List<IssueEvent>>(Web)!)
                .Where(e => e.Event == "ready_for_review")
                .Select(e => e.CreatedAt)],
            ct);

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
        => await JsonAsync<List<WorkflowRunSummary>>(
            ["run", "list", "--workflow", workflow, "--commit", sha, "--event", "pull_request", "--json", "databaseId,createdAt"], Web, ct);

    public Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
        => JsonAsync<WorkflowRun>(["run", "view", Text(id), "--json", "status,conclusion,url,jobs,createdAt"], Web, ct);

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        try
        {
            return await JsonAsync<List<RequiredCheck>>(["pr", "checks", Text(number), "--required", "--json", "name,bucket"], Web, ct);
        }
        catch (GitHubException e) when (e.Error.Contains("checks reported on the", StringComparison.Ordinal))
        {
            return [];
        }
    }

    public Task MergeAsync(int number, string sha, CancellationToken ct)
        => GhAsync(["pr", "merge", Text(number), "--squash", "--match-head-commit", sha], ct);

    public async Task<PullRequest> PullRequestAsync(int number, CancellationToken ct)
    {
        var view = await JsonAsync<PullRequestJson>(
            ["pr", "view", Text(number), "--json", "headRefOid,title,body,comments,closingIssuesReferences"], Web, ct);
        return new PullRequest(
            view.HeadRefOid, view.Title, view.Body, ToComments(view.Comments), [.. view.ClosingIssuesReferences.Select(issue => issue.Number)]);
    }

    public async Task<Issue> IssueAsync(int number, CancellationToken ct)
    {
        var view = await JsonAsync<IssueJson>(["issue", "view", Text(number), "--json", "number,title,body,comments"], Web, ct);
        return new Issue(view.Number, view.Title, view.Body, ToComments(view.Comments));
    }

    public async Task EditBodyAsync(int number, string body, CancellationToken ct)
    {
        using var scratch = new ScratchDirectory();
        var file = Path.Combine(scratch.Path, "body.md");
        await File.WriteAllTextAsync(file, body, ct);
        await GhAsync(["pr", "edit", Text(number), "--body-file", file], ct);
    }

    public async Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name, CancellationToken ct)
        => (await JsonAsync<ArtifactList>(["api", $"{actions}/artifacts?name={name}&per_page=100"], SnakeCase, ct)).Artifacts;

    public async Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name, CancellationToken ct)
        => (await JsonAsync<ArtifactList>(["api", $"{actions}/runs/{Text(run)}/artifacts?name={name}"], SnakeCase, ct)).Artifacts;

    public async Task<DateTimeOffset?> RunStartedAsync(long run, CancellationToken ct)
        => (await JsonAsync<RunView>(["api", $"{actions}/runs/{Text(run)}"], SnakeCase, ct)).RunStartedAt;

    public async Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow, CancellationToken ct)
        => [.. (await JsonAsync<RunList>(["api", $"{actions}/workflows/{workflow}/runs?per_page=20"], SnakeCase, ct)).WorkflowRuns.Select(run => run.Id)];

    public async Task<bool> DownloadAsync(Artifact artifact, string directory, CancellationToken ct)
    {
        if (artifact.WorkflowRun is not { } run)
            return false;
        var result = await runner.RunAsync("gh", ["run", "download", Text(run.Id), "--name", artifact.Name, "--dir", directory], workingDirectory, ct);
        return result.ExitCode == 0 && new BaselineFiles(directory).Exists;
    }

    public Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct)
        => PagesAsync<IReadOnlyList<OpenIssue>>(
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
        => PagesAsync<IReadOnlyList<OpenMilestone>>(
            ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"],
            pages => [.. pages
                .SelectMany(page => page.AsArray())
                .Select(m => new OpenMilestone((string)m!["title"]!, (string?)m["description"]))],
            ct);

    public Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct)
        => PagesAsync<IReadOnlyList<PullRequestRef>>(
            ["pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,closingIssuesReferences"],
            pages => [.. pages
                .SelectMany(page => page.AsArray())
                .Select(pr => new PullRequestRef(
                    (int)pr!["number"]!,
                    (string)pr["title"]!,
                    (string)pr["headRefName"]!,
                    [.. pr["closingIssuesReferences"]!.AsArray().Select(i => (int)i!["number"]!)]))],
            ct);

    internal static bool IsUnreachable(string error) => Unreachable().IsMatch(error);

    private Task<JsonArray> ConnectionAsync(int number, string name, string fields, CancellationToken ct)
    {
        var query = "query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
            + $"issue(number: $number) {{ {name}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}";
        return PagesAsync<JsonArray>(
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

    private static List<Comment> ToComments(List<CommentJson> comments)
        => [.. comments.Select(comment => new Comment(comment.Author?.Login ?? "", comment.Body, comment.Url))];

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Command(IReadOnlyList<string> arguments) => $"{arguments[0]} {arguments[1]}";

    private async Task<T> JsonAsync<T>(IReadOnlyList<string> arguments, JsonSerializerOptions options, CancellationToken ct)
    {
        var answer = await GhAsync(arguments, ct);
        try
        {
            return JsonSerializer.Deserialize<T>(answer, options) ?? throw new JsonException("null");
        }
        catch (JsonException e)
        {
            throw Unreadable(arguments, e);
        }
    }

    private Task<T> PagesAsync<T>(IReadOnlyList<string> arguments, Func<List<JsonNode>, T> read, CancellationToken ct)
        => PagesAsync(arguments, pages => Task.FromResult(read(pages)), ct);

    /// <summary>
    /// What <paramref name="read"/> makes of each JSON value <c>gh --paginate</c> printed, one a page, with nothing or
    /// anything blank between them; a page it cannot read throws <see cref="GitHubException"/>.
    /// </summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="arguments">The call.</param>
    /// <param name="read">Reads the pages.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed, or a page cannot be read.</exception>
    private async Task<T> PagesAsync<T>(IReadOnlyList<string> arguments, Func<List<JsonNode>, Task<T>> read, CancellationToken ct)
    {
        var answer = await GhAsync(arguments, ct);
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(answer), new JsonReaderOptions { AllowMultipleValues = true });
            var pages = new List<JsonNode>();
            while (reader.Read())
                pages.Add(JsonNode.Parse(ref reader)!);
            return await read(pages);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            throw Unreadable(arguments, e);
        }
    }

    private static GitHubException Unreadable(IReadOnlyList<string> arguments, Exception e)
        => new(Command(arguments), $"an answer it cannot read: {e.Message}", unreachable: false);

    private async Task<string> GhAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync("gh", arguments, workingDirectory, ct);
        if (result.ExitCode == 0)
            return result.StandardOutput;
        var error = result.StandardError.TrimEnd();
        throw new GitHubException(Command(arguments), error, IsUnreachable(error));
    }

    [GeneratedRegex(
        @"error connecting to|dial tcp|no such host|i/o timeout|TLS handshake timeout|connection (refused|reset)|network is unreachable|context deadline exceeded|unexpected EOF|HTTP 5[0-9]{2}|GraphQL: Something went wrong while executing your query",
        RegexOptions.IgnoreCase)]
    private static partial Regex Unreachable();

    private sealed record PullRequestBody(string Body);

    private sealed record PullRequestTitle(string Title);

    private sealed record IssueEvent(string Event, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

    private sealed record PullRequestJson(
        string HeadRefOid, string Title, string Body, List<CommentJson> Comments, List<IssueReference> ClosingIssuesReferences);

    private sealed record IssueJson(int Number, string Title, string Body, List<CommentJson> Comments);

    private sealed record CommentJson(AuthorJson? Author, string Body, string Url);

    private sealed record AuthorJson(string Login);

    private sealed record IssueReference(int Number);

    private sealed record ArtifactList([property: JsonRequired] IReadOnlyList<Artifact> Artifacts);

    private sealed record RunView(DateTimeOffset? RunStartedAt);

    private sealed record RunList([property: JsonRequired] IReadOnlyList<RunId> WorkflowRuns);

    private sealed record RunId(long Id);
}

/// <summary>A failed <c>gh</c> call; it stops the tool unless the tool handles it.</summary>
/// <param name="command">Its first two arguments, as messages name it.</param>
/// <param name="error">What <c>gh</c> printed, or why its answer could not be read.</param>
/// <param name="unreachable">Whether GitHub could not be reached or answered with a 5xx.</param>
public sealed class GitHubException(string command, string error, bool unreachable) : ToolStopException($"gh {command} failed: {error}")
{
    public string Command { get; } = command;

    public string Error { get; } = error;

    public bool Unreachable { get; } = unreachable;
}
