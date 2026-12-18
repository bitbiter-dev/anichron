namespace Anichron.Tools.Land;

/// <summary>The git calls landing makes, in the worktree being landed unless a method names a checkout.</summary>
internal interface IGit
{
    /// <summary>The checked-out branch, or <c>null</c> when HEAD is detached.</summary>
    Task<string?> BranchAsync();

    Task<bool> IsCleanAsync();

    Task<string> HeadAsync();

    Task<bool> FetchMasterAsync();

    /// <summary>Merges origin/master; a merge that fails is aborted.</summary>
    Task<bool> MergeMasterAsync();

    /// <summary><c>scripts/merge-review.sh --check origin/master</c>.</summary>
    Task<bool> MergesReviewedAsync();

    /// <summary>The sha of <paramref name="branch"/> on origin, or <c>null</c> when it has none.</summary>
    /// <param name="branch">The branch.</param>
    Task<string?> RemoteHeadAsync(string branch);

    Task<bool> PushAsync(string branch);

    /// <summary>Whether <paramref name="sha"/> merges into origin/master without a conflict.</summary>
    /// <param name="sha">The commit.</param>
    Task<bool> MergesCleanlyAsync(string sha);

    Task<bool> IsAncestorOfHeadAsync(string sha);

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>, or <c>null</c> when it has none.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="path">The file.</param>
    Task<string?> ShowAsync(string revision, string path);

    /// <summary>The commits after <paramref name="sha"/> that are neither merges nor on origin/master, one line each.</summary>
    /// <param name="sha">The reviewed commit.</param>
    Task<IReadOnlyList<string>> CommitsAfterAsync(string sha);

    /// <summary><c>scripts/merge-review.sh --resolved</c>: the merges after <paramref name="sha"/> that differ from git's own.</summary>
    /// <param name="sha">The reviewed commit.</param>
    Task<IReadOnlyList<string>> ResolvedMergesAsync(string sha);

    Task<string> TopLevelAsync();

    Task<string> MainCheckoutAsync();

    /// <summary>Moves this process into <paramref name="mainCheckout"/> first, so it outlives the worktree it ran in.</summary>
    /// <param name="mainCheckout">Where git runs.</param>
    /// <param name="worktree">The worktree removed.</param>
    Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree);

    Task<bool> DeleteBranchAsync(string mainCheckout, string branch);

    Task<bool> PruneAsync(string mainCheckout);
}

/// <summary>A git call that should not fail did.</summary>
/// <param name="message">The command and what git printed.</param>
public sealed class GitException(string message) : Exception(message);
