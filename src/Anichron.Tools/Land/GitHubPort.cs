using System.Text.Json;
using System.Text.Json.Serialization;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.Land;

/// <summary><see cref="IGitHub"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class GitHubPort(GhCli gh) : IGitHub
{
    private const string pullRequestFields = "state,isDraft,headRefOid,mergeStateStatus";

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
        => await gh.JsonAsync<List<OpenPullRequest>>(["pr", "list", "--head", branch, "--state", "open", "--json", "number,isDraft"], Web, ct);

    public async Task<string> BodyAsync(int number, CancellationToken ct)
        => (await gh.JsonAsync<PullRequestBody>(["pr", "view", Argument(number), "--json", "body"], Web, ct)).Body;

    public async Task<string> TitleAsync(int number, CancellationToken ct)
        => (await gh.JsonAsync<PullRequestTitle>(["pr", "view", Argument(number), "--json", "title"], Web, ct)).Title;

    public Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
        => gh.JsonAsync<PullRequestView>(["pr", "view", Argument(number), "--json", pullRequestFields], Web, ct);

    public Task MarkReadyAsync(int number, CancellationToken ct) => gh.RunAsync(["pr", "ready", Argument(number)], ct);

    public Task MarkDraftAsync(int number, CancellationToken ct) => gh.RunAsync(["pr", "ready", Argument(number), "--undo"], ct);

    public Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
        => gh.PagesAsync<IReadOnlyList<DateTimeOffset>>(
            ["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Argument(number)}/events"],
            pages => [.. pages
                .SelectMany(page => page.Deserialize<List<IssueEvent>>(Web)!)
                .Where(e => e.Event == "ready_for_review")
                .Select(e => e.CreatedAt)],
            ct);

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
        => await gh.JsonAsync<List<WorkflowRunSummary>>(
            ["run", "list", "--workflow", workflow, "--commit", sha, "--event", "pull_request", "--json", "databaseId,createdAt"], Web, ct);

    public Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
        => gh.JsonAsync<WorkflowRun>(["run", "view", Argument(id), "--json", "status,conclusion,url,jobs,createdAt"], Web, ct);

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        try
        {
            return await gh.JsonAsync<List<RequiredCheck>>(["pr", "checks", Argument(number), "--required", "--json", "name,bucket"], Web, ct);
        }
        catch (GitHubException e) when (e.Error.Contains("checks reported on the", StringComparison.Ordinal))
        {
            return [];
        }
    }

    public Task MergeAsync(int number, string sha, CancellationToken ct)
        => gh.RunAsync(["pr", "merge", Argument(number), "--squash", "--match-head-commit", sha], ct);

    private sealed record PullRequestBody(string Body);

    private sealed record PullRequestTitle(string Title);

    private sealed record IssueEvent(string Event, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);
}
