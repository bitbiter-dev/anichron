using Anichron.Tools.MarkReady;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.Dod;

/// <summary><see cref="IDodGitHub"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class DodGitHubPort(GhCli gh) : IDodGitHub
{
    public async Task<PullRequest> PullRequestAsync(int number, CancellationToken ct)
    {
        var view = await gh.JsonAsync<PullRequestJson>(
            ["pr", "view", Argument(number), "--json", "headRefOid,title,body,comments,closingIssuesReferences"], CamelCase, ct);
        return new PullRequest(
            view.HeadRefOid, view.Title, view.Body, ToComments(view.Comments), [.. view.ClosingIssuesReferences.Select(issue => issue.Number)]);
    }

    public async Task<Issue> IssueAsync(int number, CancellationToken ct)
    {
        var view = await gh.JsonAsync<IssueJson>(["issue", "view", Argument(number), "--json", "number,url,author,title,body,comments"], CamelCase, ct);
        var author = view.Author?.Login ?? "";
        var counts = author == AppLogin(ReadyMarker.Bot) || author == view.Url.Split('/')[3];
        return new Issue(view.Number, author, counts, view.Title, view.Body, ToComments(view.Comments));
    }

    public Task EditBodyAsync(int number, string body, CancellationToken ct) => gh.RunWithBodyAsync(["pr", "edit", Argument(number)], body, ct);

    private static List<Comment> ToComments(List<CommentJson> comments)
        => [.. comments.Select(comment => new Comment(comment.Author?.Login ?? "", comment.AuthorAssociation == OwnerAssociation, comment.Body, comment.Url))];

    private sealed record PullRequestJson(
        string HeadRefOid, string Title, string Body, List<CommentJson> Comments, List<IssueReference> ClosingIssuesReferences);

    private sealed record IssueJson(int Number, string Url, string Title, string Body, List<CommentJson> Comments, AuthorJson? Author = null);

    private sealed record CommentJson(string Body, string Url, string AuthorAssociation, AuthorJson? Author = null);

    private sealed record AuthorJson(string Login);

    private sealed record IssueReference(int Number);
}
