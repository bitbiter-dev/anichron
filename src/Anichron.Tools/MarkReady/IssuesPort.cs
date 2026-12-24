using System.Globalization;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.MarkReady;

/// <summary><see cref="IIssues"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class IssuesPort(GhCli gh) : IIssues
{
    public async Task<IssueView> ViewAsync(int number, CancellationToken ct)
    {
        var issue = await gh.JsonAsync<IssueJson>(
            ["issue", "view", Argument(number), "--json", "number,title,body,labels,comments"], CamelCase, ct);
        return new IssueView(
            issue.Title,
            new IssueText(issue.Number, issue.Body, [.. issue.Labels.Select(label => label.Name)], [.. issue.Comments.Select(comment => comment.Body)]));
    }

    public Task EditLabelsAsync(int number, IReadOnlyList<string> add, IReadOnlyList<string> remove, CancellationToken ct)
        => gh.RunAsync(
            ["issue", "edit", Argument(number), .. add.SelectMany(label => new[] { "--add-label", label }), .. remove.SelectMany(label => new[] { "--remove-label", label })],
            ct);

    public async Task<IReadOnlyList<DateTimeOffset>> LabelledAsync(int number, string label, CancellationToken ct)
    {
        var pages = await gh.PagesAsync<List<IssueEvent>>(
            ["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Argument(number)}/events?per_page=100"], SnakeCase, ct);
        return [.. pages.SelectMany(page => page).Where(e => e.Event == "labeled" && e.Label?.Name == label).Select(e => e.CreatedAt)];
    }

    public async Task<IReadOnlyList<ReadinessRun>> ReadinessRunsAsync(DateTimeOffset since, CancellationToken ct)
    {
        var created = since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var runs = await gh.JsonAsync<RunsJson>(
            ["api", $"repos/{{owner}}/{{repo}}/actions/workflows/issue-readiness.yml/runs?created=>={created}&per_page=100"], SnakeCase, ct);
        return runs.WorkflowRuns;
    }

    private sealed record Named(string Name);

    private sealed record CommentJson(string Body);

    private sealed record IssueJson(int Number, string Title, string Body, List<Named> Labels, List<CommentJson> Comments);

    private sealed record IssueEvent(string Event, DateTimeOffset CreatedAt, Named? Label = null);

    private sealed record RunsJson(List<ReadinessRun> WorkflowRuns);
}
