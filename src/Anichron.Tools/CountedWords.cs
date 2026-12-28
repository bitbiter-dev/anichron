namespace Anichron.Tools;

/// <summary>
/// Whose words count on an issue or a PR (<c>.claude/docs/design-process.md</c>, "Whose comments count"), for every
/// tool. <c>scripts/issue-readiness.sh</c> applies the same rule to what <c>gh</c> prints.
/// </summary>
internal static class CountedWords
{
    /// <summary>GitHub Actions' login, as a comment names it.</summary>
    public const string Bot = "github-actions";

    /// <summary>GitHub's <c>authorAssociation</c> of the repository owner's account, which the maintainer and the agents share.</summary>
    public const string OwnerAssociation = "OWNER";

    /// <summary>Whether a comment counts: the repository owner's account wrote it.</summary>
    /// <param name="authorAssociation">GitHub's <c>authorAssociation</c> of the comment.</param>
    public static bool OfComment(string authorAssociation) => authorAssociation == OwnerAssociation;

    /// <summary>Whether an issue's title and body count: the repository owner's account or GitHub Actions opened it.</summary>
    /// <param name="author">The login of who opened it, an app's as <see cref="GhCli.AppLogin"/> gives it, or <c>null</c> for a deleted account.</param>
    /// <param name="url">The issue's link, which names the owner.</param>
    public static bool OfIssue(string? author, string url) => author == GhCli.AppLogin(Bot) || author == url.Split('/')[3];
}
