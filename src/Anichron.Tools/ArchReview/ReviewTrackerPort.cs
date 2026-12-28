using System.Text.Json.Nodes;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.ArchReview;

/// <summary><see cref="IReviewTracker"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class ReviewTrackerPort(GhCli gh) : IReviewTracker
{
    private const string repository = "repos/{owner}/{repo}";

    public async Task<ReviewIssue> IssueAsync(int number, CancellationToken ct)
    {
        var issue = await gh.JsonAsync<IssueJson>(["api", IssuePath(number)], SnakeCase, ct);
        return new ReviewIssue(issue.Id, issue.Number, issue.State, [.. issue.Labels.Select(label => label.Name)], issue.Milestone);
    }

    public async Task<string> DescriptionAsync(int milestone, CancellationToken ct)
        => (await gh.JsonAsync<MilestoneJson>(["api", MilestonePath(milestone)], SnakeCase, ct)).Description ?? "";

    public Task DescribeAsync(int milestone, string description, CancellationToken ct)
        => gh.RunWithFileAsync(
            ["api", "--method", "PATCH", MilestonePath(milestone), "--silent"],
            "--input",
            new JsonObject { ["description"] = description }.ToJsonString(),
            ct);

    public async Task<IReadOnlyList<int>> BlockersAsync(int number, CancellationToken ct)
        => [.. (await gh.PagesAsync<List<NumberJson>>(["api", "--paginate", $"{BlockersPath(number)}?per_page=100"], SnakeCase, ct))
            .SelectMany(page => page).Select(issue => issue.Number)];

    public Task BlockAsync(int number, ReviewIssue blocker, CancellationToken ct)
        => gh.RunAsync(["api", "--method", "POST", BlockersPath(number), "--silent", "-F", $"issue_id={Argument(blocker.Id)}"], ct);

    public Task CloseAsync(int number, string comment, CancellationToken ct)
        => gh.RunAsync(["issue", "close", Argument(number), "--comment", comment], ct);

    private static string IssuePath(int number) => $"{repository}/issues/{Argument(number)}";

    private static string BlockersPath(int number) => $"{IssuePath(number)}/dependencies/blocked_by";

    private static string MilestonePath(int number) => $"{repository}/milestones/{Argument(number)}";

    private sealed record Named(string Name);

    private sealed record NumberJson(int Number);

    private sealed record IssueJson(long Id, int Number, string State, List<Named> Labels, ReviewMilestone? Milestone = null);

    private sealed record MilestoneJson(string? Description = null);
}
