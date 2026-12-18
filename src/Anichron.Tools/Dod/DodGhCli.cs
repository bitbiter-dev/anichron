using Anichron.Tools.Processes;
using System.Globalization;
using System.Text.Json;

namespace Anichron.Tools.Dod;

/// <summary>Runs <c>gh</c> in <paramref name="workingDirectory"/>.</summary>
/// <param name="runner">Starts <c>gh</c>.</param>
/// <param name="workingDirectory">A directory in the PR's worktree.</param>
internal sealed class DodGhCli(IProcessRunner runner, string workingDirectory) : IDodGitHub
{
    private static JsonSerializerOptions Json => new(JsonSerializerDefaults.Web);

    public async Task<PullRequest> PullRequestAsync(int number, CancellationToken ct)
    {
        var view = Parse<PullRequestJson>(await GhAsync(
            ["pr", "view", Text(number), "--json", "headRefOid,baseRefOid,title,body,comments,closingIssuesReferences"], ct));
        return new PullRequest(
            view.HeadRefOid, view.BaseRefOid, view.Title, view.Body, ToComments(view.Comments), [.. view.ClosingIssuesReferences.Select(issue => issue.Number)]);
    }

    public async Task<Issue> IssueAsync(int number, CancellationToken ct)
    {
        var view = Parse<IssueJson>(await GhAsync(["issue", "view", Text(number), "--json", "number,title,body,comments"], ct));
        return new Issue(view.Number, view.Title, view.Body, ToComments(view.Comments));
    }

    public async Task EditBodyAsync(int number, string body, CancellationToken ct)
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(file, body, ct);
            await GhAsync(["pr", "edit", Text(number), "--body-file", file], ct);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static List<Comment> ToComments(List<CommentJson> comments)
        => [.. comments.Select(comment => new Comment(comment.Author?.Login ?? "", comment.Body, comment.Url))];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    private async Task<string> GhAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync("gh", arguments, workingDirectory, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new DodStopException($"gh {arguments[0]} {arguments[1]} failed: {result.StandardError.TrimEnd()}");
    }

    private sealed record PullRequestJson(
        string HeadRefOid, string BaseRefOid, string Title, string Body, List<CommentJson> Comments, List<IssueReference> ClosingIssuesReferences);

    private sealed record IssueJson(int Number, string Title, string Body, List<CommentJson> Comments);

    private sealed record CommentJson(AuthorJson? Author, string Body, string Url);

    private sealed record AuthorJson(string Login);

    private sealed record IssueReference(int Number);
}
