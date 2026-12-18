using Anichron.Tools.Processes;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Land;

internal sealed partial class GhCli(IProcessRunner runner, string workingDirectory) : IGitHub
{
    private const string pullRequestFields = "state,isDraft,headRefOid,mergeStateStatus,statusCheckRollup";

    private static JsonSerializerOptions Json => new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
        => Parse<List<OpenPullRequest>>(
            await GhAsync(["pr", "list", "--head", branch, "--state", "open", "--json", "number,isDraft"], ct));

    public async Task<string> BodyAsync(int number, CancellationToken ct)
        => Parse<PullRequestBody>(await GhAsync(["pr", "view", Text(number), "--json", "body"], ct)).Body;

    public async Task<string> TitleAsync(int number, CancellationToken ct)
        => Parse<PullRequestTitle>(await GhAsync(["pr", "view", Text(number), "--json", "title"], ct)).Title;

    public async Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
        => Parse<PullRequestView>(await GhAsync(["pr", "view", Text(number), "--json", pullRequestFields], ct));

    public Task MarkReadyAsync(int number, CancellationToken ct)
        => GhAsync(["pr", "ready", Text(number)], ct);

    public Task MarkDraftAsync(int number, CancellationToken ct)
        => GhAsync(["pr", "ready", Text(number), "--undo"], ct);

    public async Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
    {
        var pages = await GhAsync(["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Text(number)}/events"], ct);
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(pages), new JsonReaderOptions { AllowMultipleValues = true });
        var events = new List<DateTimeOffset>();
        while (reader.Read())
        {
            events.AddRange(
                JsonSerializer.Deserialize<List<IssueEvent>>(ref reader, Json)!
                    .Where(e => e.Event == "ready_for_review")
                    .Select(e => e.CreatedAt));
        }

        return events;
    }

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
        => Parse<List<WorkflowRunSummary>>(await GhAsync(
            ["run", "list", "--workflow", workflow, "--commit", sha, "--event", "pull_request", "--json", "databaseId,createdAt"],
            ct));

    public async Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
        => Parse<WorkflowRun>(await GhAsync(
            ["run", "view", id.ToString(CultureInfo.InvariantCulture), "--json", "status,conclusion,url,jobs,createdAt"], ct));

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        try
        {
            return Parse<List<RequiredCheck>>(
                await GhAsync(["pr", "checks", Text(number), "--required", "--json", "name,bucket"], ct));
        }
        catch (GitHubException e) when (e.Message.Contains("checks reported on the", StringComparison.Ordinal))
        {
            return [];
        }
    }

    public Task MergeAsync(int number, string sha, CancellationToken ct)
        => GhAsync(["pr", "merge", Text(number), "--squash", "--match-head-commit", sha], ct);

    internal static bool IsUnreachable(string error) => Unreachable().IsMatch(error);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    private async Task<string> GhAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync("gh", arguments, workingDirectory, ct);
        if (result.ExitCode != 0)
        {
            var error = result.StandardError.TrimEnd();
            throw new GitHubException($"{arguments[0]} {arguments[1]}", error, IsUnreachable(error));
        }

        return result.StandardOutput;
    }

    [GeneratedRegex(
        @"error connecting to|dial tcp|no such host|i/o timeout|TLS handshake timeout|connection (refused|reset)|network is unreachable|context deadline exceeded|unexpected EOF|HTTP 5[0-9]{2}|GraphQL: Something went wrong while executing your query",
        RegexOptions.IgnoreCase)]
    private static partial Regex Unreachable();

    private sealed record PullRequestBody(string Body);

    private sealed record PullRequestTitle(string Title);

    private sealed record IssueEvent(string Event, [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);
}
