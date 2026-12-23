using Anichron.Tools.Dod;
using Anichron.Tools.Land;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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

    private static JsonSerializerOptions CamelCase => Strict(JsonNamingPolicy.CamelCase);

    private static JsonSerializerOptions SnakeCase => Strict(JsonNamingPolicy.SnakeCaseLower);

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
        => await JsonAsync<List<OpenPullRequest>>(["pr", "list", "--head", branch, "--state", "open", "--json", "number,isDraft"], CamelCase, ct);

    public async Task<string> BodyAsync(int number, CancellationToken ct)
        => (await JsonAsync<PullRequestBody>(["pr", "view", Text(number), "--json", "body"], CamelCase, ct)).Body;

    public async Task<string> TitleAsync(int number, CancellationToken ct)
        => (await JsonAsync<PullRequestTitle>(["pr", "view", Text(number), "--json", "title"], CamelCase, ct)).Title;

    public Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
        => JsonAsync<PullRequestView>(["pr", "view", Text(number), "--json", pullRequestFields], CamelCase, ct);

    public Task MarkReadyAsync(int number, CancellationToken ct) => GhAsync(["pr", "ready", Text(number)], ct);

    public Task MarkDraftAsync(int number, CancellationToken ct) => GhAsync(["pr", "ready", Text(number), "--undo"], ct);

    public async Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
    {
        var pages = await PagesAsync<List<IssueEvent>>(
            ["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Text(number)}/events"], SnakeCase, ct);
        return [.. pages.SelectMany(page => page).Where(e => e.Event == "ready_for_review").Select(e => e.CreatedAt)];
    }

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
        => await JsonAsync<List<WorkflowRunSummary>>(
            ["run", "list", "--workflow", workflow, "--commit", sha, "--event", "pull_request", "--json", "databaseId,createdAt"], CamelCase, ct);

    public Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
        => JsonAsync<WorkflowRun>(["run", "view", Text(id), "--json", "status,conclusion,url,jobs,createdAt"], CamelCase, ct);

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        try
        {
            return await JsonAsync<List<RequiredCheck>>(["pr", "checks", Text(number), "--required", "--json", "name,bucket"], CamelCase, ct);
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
            ["pr", "view", Text(number), "--json", "headRefOid,title,body,comments,closingIssuesReferences"], CamelCase, ct);
        return new PullRequest(
            view.HeadRefOid, view.Title, view.Body, ToComments(view.Comments), [.. view.ClosingIssuesReferences.Select(issue => issue.Number)]);
    }

    public async Task<Issue> IssueAsync(int number, CancellationToken ct)
    {
        var view = await JsonAsync<IssueJson>(["issue", "view", Text(number), "--json", "number,title,body,comments"], CamelCase, ct);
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
        return result.ExitCode == 0;
    }

    public async Task<IReadOnlyList<OpenIssue>> OpenIssuesAsync(CancellationToken ct)
    {
        var pages = await PagesAsync<IssuesAnswer>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-f", $"query={issueQuery}"], CamelCase, ct);
        var issues = new List<OpenIssue>();
        foreach (var issue in pages.SelectMany(page => page.Data.Repository.Issues.Nodes))
        {
            var labels = await AllNodesAsync(issue.Number, "labels", "name", issue.Labels, ct);
            var assignees = await AllNodesAsync(issue.Number, "assignees", "login", issue.Assignees, ct);
            var subIssues = await AllNodesAsync(issue.Number, "subIssues", "number state", issue.SubIssues, ct);
            issues.Add(new OpenIssue(
                issue.Number,
                issue.Title,
                issue.Body,
                issue.Author?.Login,
                [.. labels.Select(label => label.Name)],
                issue.Milestone?.Title,
                [.. assignees.Select(assignee => assignee.Login)],
                issue.IssueDependenciesSummary.BlockedBy,
                issue.IssueDependenciesSummary.Blocking,
                issue.Parent?.Number,
                [.. subIssues.Where(subIssue => subIssue.State == "OPEN").Select(subIssue => subIssue.Number)],
                await AllNodesAsync(issue.Number, "comments", "body createdAt", issue.Comments, ct)));
        }

        return issues;
    }

    public async Task<IReadOnlyList<OpenMilestone>> OpenMilestonesAsync(CancellationToken ct)
        => [.. (await PagesAsync<List<OpenMilestone>>(
            ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"], SnakeCase, ct)).SelectMany(page => page)];

    public async Task<IReadOnlyList<PullRequestRef>> AllOpenPullRequestsAsync(CancellationToken ct)
    {
        var pullRequests = await JsonAsync<List<PullRequestRefJson>>(
            ["pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,closingIssuesReferences"], CamelCase, ct);
        return [.. pullRequests.Select(pr => new PullRequestRef(
            pr.Number, pr.Title, pr.HeadRefName, [.. pr.ClosingIssuesReferences.Select(issue => issue.Number)]))];
    }

    internal static bool IsUnreachable(string error) => Unreachable().IsMatch(error);

    private async Task<IReadOnlyList<T>> AllNodesAsync<T>(
        int number, string name, string fields, Connection<T> firstPage, CancellationToken ct)
    {
        if (!firstPage.PageInfo.HasNextPage)
            return firstPage.Nodes;
        var query = "query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { "
            + $"issue(number: $number) {{ {name}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}";
        var pages = await PagesAsync<IssueAnswer<T>>(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-F", $"number={number}", "-f", $"query={query}"],
            CamelCase,
            ct);
        return [.. pages.SelectMany(page => page.Data.Repository.Issue.Values).SelectMany(connection => connection.Nodes)];
    }

    /// <summary>Options that refuse an answer lacking a field its record has no default for, or holding a <c>null</c> it does not allow.</summary>
    /// <param name="naming">How the answer names its fields.</param>
    private static JsonSerializerOptions Strict(JsonNamingPolicy naming) => new()
    {
        PropertyNamingPolicy = naming,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RefuseNullItems } },
    };

    private static void RefuseNullItems(JsonTypeInfo type)
    {
        if (type.Kind == JsonTypeInfoKind.Enumerable)
        {
            type.OnDeserialized = list =>
            {
                if (((IEnumerable)list).Cast<object?>().Contains(null))
                    throw new JsonException("null in a list");
            };
        }
    }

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

    /// <summary>
    /// Each JSON value <c>gh --paginate</c> printed, one a page, with nothing or anything blank between them.
    /// </summary>
    /// <typeparam name="T">A page.</typeparam>
    /// <param name="arguments">The call.</param>
    /// <param name="options">How a page is read.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed, or a page cannot be read.</exception>
    private async Task<List<T>> PagesAsync<T>(IReadOnlyList<string> arguments, JsonSerializerOptions options, CancellationToken ct)
    {
        var answer = await GhAsync(arguments, ct);
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(answer), new JsonReaderOptions { AllowMultipleValues = true });
            var pages = new List<T>();
            while (reader.Read())
                pages.Add(JsonSerializer.Deserialize<T>(ref reader, options) ?? throw new JsonException("null"));
            return pages;
        }
        catch (JsonException e)
        {
            throw Unreadable(arguments, e);
        }
    }

    private static GitHubException Unreadable(IReadOnlyList<string> arguments, JsonException e)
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

    private sealed record IssueEvent(string Event, DateTimeOffset CreatedAt);

    private sealed record PullRequestJson(
        string HeadRefOid, string Title, string Body, List<CommentJson> Comments, List<IssueReference> ClosingIssuesReferences);

    private sealed record IssueJson(int Number, string Title, string Body, List<CommentJson> Comments);

    private sealed record CommentJson(string Body, string Url, AuthorJson? Author = null);

    private sealed record AuthorJson(string Login);

    private sealed record IssueReference(int Number);

    private sealed record ArtifactList(IReadOnlyList<Artifact> Artifacts);

    private sealed record RunView(DateTimeOffset? RunStartedAt = null);

    private sealed record RunList(IReadOnlyList<RunId> WorkflowRuns);

    private sealed record RunId(long Id);

    private sealed record PullRequestRefJson(int Number, string Title, string HeadRefName, List<IssueReference> ClosingIssuesReferences);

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
        string Title,
        string Body,
        AuthorJson? Author,
        MilestoneNode? Milestone,
        Dependencies IssueDependenciesSummary,
        IssueReference? Parent,
        Connection<LabelNode> Labels,
        Connection<AuthorJson> Assignees,
        Connection<SubIssueNode> SubIssues,
        Connection<IssueComment> Comments);

    private sealed record MilestoneNode(string Title);

    private sealed record Dependencies(int BlockedBy, int Blocking);

    private sealed record LabelNode(string Name);

    private sealed record SubIssueNode(int Number, string State);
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
