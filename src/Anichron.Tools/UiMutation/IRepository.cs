namespace Anichron.Tools.UiMutation;

/// <summary>
/// The git calls the UI mutation commands make, run at the checkout's top level. Paths are relative to it.
/// Each throws <see cref="UiMutationStopException"/> when a call that should not fail does.
/// </summary>
internal interface IRepository
{
    /// <summary>The checkout's top level.</summary>
    Task<string> RootAsync();

    /// <summary>The merge-base of <paramref name="reference"/> and HEAD, or <c>null</c> when there is none.</summary>
    /// <param name="reference">The ref.</param>
    Task<string?> MergeBaseAsync(string reference);

    /// <summary>
    /// The files under <paramref name="paths"/> the working tree changed since <paramref name="commit"/>:
    /// committed, staged, unstaged, deleted or untracked, sorted.
    /// </summary>
    /// <param name="commit">The commit.</param>
    /// <param name="paths">The paths.</param>
    Task<IReadOnlyList<string>> ChangedSinceAsync(string commit, IReadOnlyList<string> paths);

    Task<bool> HasCommitAsync(string sha);

    /// <summary>The hash of <paramref name="commit"/>'s tree entries for <paramref name="paths"/>, then <paramref name="appended"/>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="paths">The paths.</param>
    /// <param name="appended">Lines hashed after the entries.</param>
    Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended);

    /// <summary>The text of <paramref name="path"/> in <paramref name="commit"/>, or <c>null</c> when it has none.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="path">The path.</param>
    Task<string?> ShowAsync(string commit, string path);

    /// <summary>The text of <paramref name="path"/> in the working tree, or <c>null</c> when it has none.</summary>
    /// <param name="path">The path.</param>
    Task<string?> WorkingTextAsync(string path);

    /// <summary>Whether the working tree or index changes <paramref name="paths"/>.</summary>
    /// <param name="paths">The paths.</param>
    Task<bool> IsDirtyAsync(IReadOnlyList<string> paths);

    Task<string> HeadAsync();

    Task<string> HeadTreeAsync();

    Task<bool> HasParentAsync();

    Task<bool> IsAncestorOfHeadAsync(string sha);

    /// <summary>How many commits <paramref name="sha"/> has, itself included.</summary>
    /// <param name="sha">The commit.</param>
    Task<int> DepthAsync(string sha);

    /// <summary>Whether <paramref name="paths"/> differ between <paramref name="from"/> and <paramref name="to"/>, or cannot be compared.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    /// <param name="paths">The paths.</param>
    Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths);

    /// <summary>The tracked files under <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    Task<IReadOnlyList<string>> TrackedAsync(string path);

    /// <summary>The unified diff, with no context, of two files outside the index; carriage returns at line ends ignored.</summary>
    /// <param name="before">The old file.</param>
    /// <param name="after">The new file.</param>
    Task<string> DiffFilesAsync(string before, string after);
}
