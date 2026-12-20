namespace Anichron.Tools.Land;

/// <summary>The git calls landing makes, in the worktree being landed unless a method names a checkout.</summary>
internal interface IGit
{
    /// <summary>The checked-out branch, or <c>null</c> when HEAD is detached.</summary>
    /// <param name="ct">A signal.</param>
    Task<string?> BranchAsync(CancellationToken ct);

    /// <summary>Whether the working tree or index changes <paramref name="paths"/>, or anything when there are none.</summary>
    /// <param name="paths">The paths.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct);

    Task<string> HeadAsync(CancellationToken ct);

    Task<bool> FetchMasterAsync(CancellationToken ct);

    /// <summary>Merges origin/master; a merge that fails is aborted.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> MergeMasterAsync(CancellationToken ct);

    /// <summary><c>scripts/merge-review.sh --check origin/master</c>.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> MergesReviewedAsync(CancellationToken ct);

    /// <summary>The sha of <paramref name="branch"/> on origin, or <c>null</c> when it has none.</summary>
    /// <param name="branch">The branch.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> RemoteHeadAsync(string branch, CancellationToken ct);

    Task<bool> PushAsync(string branch, CancellationToken ct);

    /// <summary>Whether <paramref name="sha"/> merges into origin/master without a conflict.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> MergesCleanlyAsync(string sha, CancellationToken ct);

    Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct);

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>, or <c>null</c> when it has none.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="path">The file.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ShowAsync(string revision, string path, CancellationToken ct);

    /// <summary>The commits after <paramref name="sha"/> that are neither merges nor on origin/master, oldest first.</summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<ListedCommit>> CommitsAfterAsync(string sha, CancellationToken ct);

    /// <summary><c>scripts/merge-review.sh --resolved</c>: the merges after <paramref name="sha"/> that differ from git's own.</summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<ListedCommit>> ResolvedMergesAsync(string sha, CancellationToken ct);

    Task<string> TopLevelAsync(CancellationToken ct);

    Task<string> MainCheckoutAsync(CancellationToken ct);

    Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree, CancellationToken ct);

    Task<bool> DeleteBranchAsync(string mainCheckout, string branch, CancellationToken ct);

    Task<bool> PruneAsync(string mainCheckout, CancellationToken ct);
}
