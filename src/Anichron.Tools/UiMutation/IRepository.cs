namespace Anichron.Tools.UiMutation;

/// <summary>
/// The git calls the UI mutation commands make, run at the checkout's top level. Paths are relative to it.
/// Each throws <see cref="GitException"/> when a call that should not fail does.
/// </summary>
internal interface IRepository
{
    /// <summary>The checkout's top level.</summary>
    /// <param name="ct">A signal.</param>
    Task<string> TopLevelAsync(CancellationToken ct);

    /// <summary>The merge-base of <paramref name="reference"/> and HEAD, or <c>null</c> when there is none.</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> MergeBaseAsync(string reference, CancellationToken ct);

    /// <summary>
    /// The files under <paramref name="pathspecs"/> the working tree changed since <paramref name="mergeBase"/>:
    /// committed, staged, unstaged or untracked, and deleted when <paramref name="deleted"/>, sorted ordinally; a rename
    /// counts as both its paths.
    /// </summary>
    /// <param name="mergeBase">The commit.</param>
    /// <param name="pathspecs">The paths.</param>
    /// <param name="deleted">Whether a deleted path counts.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> ChangedAsync(string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct);

    Task<bool> HasCommitAsync(string sha, CancellationToken ct);

    /// <summary>The hash of <paramref name="commit"/>'s tree entries for <paramref name="paths"/>, then <paramref name="appended"/>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="paths">The paths.</param>
    /// <param name="appended">Lines hashed after the entries.</param>
    /// <param name="ct">A signal.</param>
    Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended, CancellationToken ct);

    /// <summary>The text of <paramref name="path"/> in <paramref name="commit"/>, or <c>null</c> when it has none.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="path">The path.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ShowAsync(string commit, string path, CancellationToken ct);

    /// <summary>The text of <paramref name="path"/> in the working tree, or <c>null</c> when it has none.</summary>
    /// <param name="path">The path.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> WorkingTextAsync(string path, CancellationToken ct);

    /// <summary>Whether the working tree or index changes <paramref name="paths"/>.</summary>
    /// <param name="paths">The paths.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct);

    Task<string> HeadAsync(CancellationToken ct);

    Task<string> HeadTreeAsync(CancellationToken ct);

    Task<bool> HasParentAsync(CancellationToken ct);

    Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct);

    /// <summary>How many commits <paramref name="sha"/> has, itself included.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">A signal.</param>
    Task<int> DepthAsync(string sha, CancellationToken ct);

    /// <summary>Whether <paramref name="paths"/> differ between <paramref name="from"/> and <paramref name="to"/>, or cannot be compared.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    /// <param name="paths">The paths.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths, CancellationToken ct);

    /// <summary>The tracked files under <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> TrackedAsync(string path, CancellationToken ct);

    /// <summary>The unified diff, with no context, of two files outside the index; carriage returns at line ends ignored.</summary>
    /// <param name="before">The old file.</param>
    /// <param name="after">The new file.</param>
    /// <param name="ct">A signal.</param>
    Task<string> DiffFilesAsync(string before, string after, CancellationToken ct);
}
