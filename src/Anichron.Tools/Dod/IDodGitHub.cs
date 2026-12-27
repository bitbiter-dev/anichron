namespace Anichron.Tools.Dod;

/// <summary>The GitHub calls the Definition of Done tool makes. Each throws <see cref="GitHubException"/> when it fails.</summary>
internal interface IDodGitHub
{
    Task<PullRequest> PullRequestAsync(int number, CancellationToken ct);

    Task<Issue> IssueAsync(int number, CancellationToken ct);

    Task EditBodyAsync(int number, string body, CancellationToken ct);
}

/// <summary>A PR, as the tool reads it.</summary>
/// <param name="HeadRefOid">The head's sha.</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The body.</param>
/// <param name="Comments">The comments, oldest first.</param>
/// <param name="ClosingIssues">The numbers of the issues it closes.</param>
internal sealed record PullRequest(
    string HeadRefOid,
    string Title,
    string Body,
    IReadOnlyList<Comment> Comments,
    IReadOnlyList<int> ClosingIssues);

/// <summary>A PR or issue comment.</summary>
/// <param name="Author">The author's login.</param>
/// <param name="ByOwner">Whether the repository owner's account wrote it.</param>
/// <param name="Body">The text.</param>
/// <param name="Url">Its link.</param>
internal sealed record Comment(string Author, bool ByOwner, string Body, string Url);

/// <summary>An issue the PR closes.</summary>
/// <param name="Number">The number.</param>
/// <param name="Author">The login of who opened it, an app's as <see cref="GhCli.AppLogin"/> gives it; empty for a deleted account.</param>
/// <param name="TextCounts">Whether the title and body count: the repository owner's account or GitHub Actions opened it (<c>.claude/docs/design-process.md</c>, "Whose comments count").</param>
/// <param name="Title">The title.</param>
/// <param name="Body">The body.</param>
/// <param name="Comments">The comments, oldest first.</param>
internal sealed record Issue(int Number, string Author, bool TextCounts, string Title, string Body, IReadOnlyList<Comment> Comments);
