using static Anichron.Tools.GhCli;

namespace Anichron.Tools.Releasing;

/// <summary><see cref="IReleaseGitHub"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class ReleaseGitHubPort(GhCli gh) : IReleaseGitHub
{
    private const string label = "release-record";

    public async Task<IReadOnlyList<TagRuleset>> RulesetsAsync(CancellationToken ct)
    {
        var rulesets = new List<TagRuleset>();
        foreach (var listed in await gh.JsonAsync<List<Listed>>(["api", "repos/{owner}/{repo}/rulesets?targets=tag"], SnakeCase, ct))
            rulesets.Add(await gh.JsonAsync<TagRuleset>(["api", $"repos/{{owner}}/{{repo}}/rulesets/{Argument(listed.Id)}"], SnakeCase, ct));
        return rulesets;
    }

    public async Task<IReadOnlyList<RecordIssue>> OpenRecordsAsync(CancellationToken ct)
        => await gh.JsonAsync<List<RecordIssue>>(["issue", "list", "--label", label, "--state", "open", "--json", "number,url,body"], CamelCase, ct);

    public async Task<RecordIssue> OpenRecordAsync(string title, string body, CancellationToken ct)
    {
        var url = (await gh.RunWithBodyAsync(["issue", "create", "--title", title, "--label", label], body, ct)).Trim();
        return int.TryParse(url[(url.LastIndexOf('/') + 1)..], out var number)
            ? new RecordIssue(number, url, body)
            : throw new ToolStopException($"gh issue create named no issue: {url}");
    }

    public Task EditRecordAsync(int number, string body, CancellationToken ct) => gh.RunWithBodyAsync(["issue", "edit", Argument(number)], body, ct);

    public Task CloseRecordAsync(int number, bool completed, CancellationToken ct)
        => gh.RunAsync(["issue", "close", Argument(number), "--reason", completed ? "completed" : "not planned"], ct);

    public async Task<GateCheck?> GateAsync(string commit, CancellationToken ct)
        => (await gh.JsonAsync<CheckRuns>(["api", $"repos/{{owner}}/{{repo}}/commits/{commit}/check-runs?check_name=CI%20gate"], SnakeCase, ct))
            .Runs.MaxBy(check => check.StartedAt);

    public async Task<IReadOnlyList<GateIssue>> OpenIssuesAsync(string label, CancellationToken ct)
        => await gh.JsonAsync<List<GateIssue>>(
            ["issue", "list", "--label", label, "--state", "open", "--limit", "1000", "--json", "number,title"], CamelCase, ct);

    public async Task<ReleaseView?> ReleaseAsync(string tag, CancellationToken ct)
    {
        try
        {
            return await gh.JsonAsync<ReleaseView>(["release", "view", tag, "--json", "isDraft,body,url"], CamelCase, ct);
        }
        // Stryker disable once Block
        catch (GitHubException e) when (e.Error == "release not found")
        {
            return null;
        }
    }

    public async Task<string?> NewestPublishedAsync(CancellationToken ct)
        => (await gh.JsonAsync<List<Published>>(["release", "list", "--exclude-drafts", "--limit", "1", "--json", "tagName"], CamelCase, ct))
            .SingleOrDefault()?.TagName;

    public async Task<ReleaseRun?> RunAsync(string tag, CancellationToken ct)
        => (await gh.JsonAsync<List<ReleaseRun>>(
            [
                "run", "list", "--workflow", "release.yml", "--branch", tag, "--event", "push", "--limit", "1",
                "--json", "databaseId,status,conclusion,url",
            ],
            CamelCase,
            ct)).SingleOrDefault();

    public Task<string> FailedLogAsync(long id, CancellationToken ct) => gh.RunAsync(["run", "view", Argument(id), "--log-failed"], ct);

    public Task PublishAsync(string tag, string notes, CancellationToken ct)
        => gh.RunWithFileAsync(["release", "edit", tag, "--verify-tag", "--draft=false"], "--notes-file", notes, ct);

    private sealed record Listed(long Id);

    private sealed record Published(string TagName);

    private sealed record CheckRuns([property: System.Text.Json.Serialization.JsonPropertyName("check_runs")] IReadOnlyList<GateCheck> Runs);
}
