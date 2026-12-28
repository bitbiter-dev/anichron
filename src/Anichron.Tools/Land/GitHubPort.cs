using static Anichron.Tools.GhCli;

namespace Anichron.Tools.Land;

/// <summary><see cref="IGitHub"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class GitHubPort(GhCli gh) : IGitHub
{
    private const string pullRequestFields = "state,isDraft,headRefOid,mergeStateStatus";

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
    {
        var pullRequests = await gh.JsonAsync<List<ListedPullRequest>>(
            ["pr", "list", "--head", branch, "--state", "open", "--limit", "1000", "--json", "number,isDraft,baseRefName,isCrossRepository"], CamelCase, ct);
        return [.. pullRequests.Where(pr => !pr.IsCrossRepository).Select(pr => new OpenPullRequest(pr.Number, pr.IsDraft, pr.BaseRefName))];
    }

    public async Task<string> BodyAsync(int number, CancellationToken ct)
        => (await gh.JsonAsync<PullRequestBody>(["pr", "view", Argument(number), "--json", "body"], CamelCase, ct)).Body;

    public async Task<string> TitleAsync(int number, CancellationToken ct)
        => (await gh.JsonAsync<PullRequestTitle>(["pr", "view", Argument(number), "--json", "title"], CamelCase, ct)).Title;

    public Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
        => gh.JsonAsync<PullRequestView>(["pr", "view", Argument(number), "--json", pullRequestFields], CamelCase, ct);

    public Task MarkReadyAsync(int number, CancellationToken ct) => gh.RunAsync(["pr", "ready", Argument(number)], ct);

    public Task MarkDraftAsync(int number, CancellationToken ct) => gh.RunAsync(["pr", "ready", Argument(number), "--undo"], ct);

    public async Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
        => [.. (await IssueEvents.ReadAsync(gh, number, ct)).Where(e => e.Event == "ready_for_review").Select(e => e.CreatedAt)];

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
        => await gh.JsonAsync<List<WorkflowRunSummary>>(
            ["run", "list", "--workflow", workflow, "--commit", sha, "--event", "pull_request", "--json", "databaseId,status,createdAt"], CamelCase, ct);

    public Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
        => gh.JsonAsync<WorkflowRun>(["run", "view", Argument(id), "--json", "status,conclusion,url,jobs,createdAt"], CamelCase, ct);

    public Task CancelRunAsync(long id, CancellationToken ct) => gh.RunAsync(["run", "cancel", Argument(id)], ct);

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        var master = await gh.JsonAsync<Branch>(["api", "repos/{owner}/{repo}/branches/master"], SnakeCase, ct);
        return RequiredChecks.Of(master.Protection.RequiredStatusChecks.Contexts, await ReportedChecksAsync(number, ct));
    }

    /// <summary>The required checks that have reported, the only ones <c>gh pr checks --required</c> lists.</summary>
    /// <param name="number">The PR.</param>
    /// <param name="ct">Stops the call.</param>
    private async Task<IReadOnlyList<RequiredCheck>> ReportedChecksAsync(int number, CancellationToken ct)
    {
        try
        {
            return await gh.JsonAsync<List<RequiredCheck>>(["pr", "checks", Argument(number), "--required", "--json", "name,bucket"], CamelCase, ct);
        }
        catch (GitHubException e) when (e.Error.Contains("checks reported on the", StringComparison.Ordinal))
        {
            return [];
        }
    }

    public Task MergeAsync(int number, string sha, CancellationToken ct)
        => gh.RunAsync(["pr", "merge", Argument(number), "--squash", "--match-head-commit", sha], ct);

    private sealed record Branch(BranchProtection Protection);

    private sealed record BranchProtection(RequiredStatusChecks RequiredStatusChecks);

    private sealed record RequiredStatusChecks(IReadOnlyList<string> Contexts);

    private sealed record PullRequestBody(string Body);

    private sealed record PullRequestTitle(string Title);

    private sealed record ListedPullRequest(int Number, bool IsDraft, string BaseRefName, bool IsCrossRepository);
}
