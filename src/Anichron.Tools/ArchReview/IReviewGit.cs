namespace Anichron.Tools.ArchReview;

/// <summary>The commits an architecture review reads and marks.</summary>
internal interface IReviewGit
{
    /// <summary>Fetches origin's master.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> FetchMasterAsync(CancellationToken ct);

    /// <summary>The full sha of the commit <paramref name="revision"/> names, or <c>null</c>.</summary>
    /// <param name="revision">The revision.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ResolveAsync(string revision, CancellationToken ct);

    /// <summary>Whether <paramref name="descendant"/> is <paramref name="ancestor"/> or has it in its history.</summary>
    /// <param name="ancestor">The older commit.</param>
    /// <param name="descendant">The newer commit.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken ct);

    /// <summary>origin's refs of the reviews, each with its commit.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyDictionary<string, string>> ReviewRefsAsync(CancellationToken ct);

    /// <summary>Pushes <paramref name="commit"/> as <paramref name="reference"/>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="reference">The full ref name.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> PushAsync(string commit, string reference, CancellationToken ct);
}
