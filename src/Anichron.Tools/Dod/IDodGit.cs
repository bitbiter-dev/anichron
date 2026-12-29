namespace Anichron.Tools.Dod;

/// <summary>The git reads the Definition of Done tool makes, in the worktree it runs in.</summary>
internal interface IDodGit
{
    /// <summary>The revision that is the files as they lie in the worktree, uncommitted and untracked ones included.</summary>
    const string WorkingTree = "the working tree";

    Task<string> HeadAsync(CancellationToken ct);

    Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct);

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>, or <c>null</c> when it has none.</summary>
    /// <param name="revision">The commit, or <see cref="WorkingTree"/>.</param>
    /// <param name="path">The file, from the top level.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ShowAsync(string revision, string path, CancellationToken ct);

    /// <summary>The paths of the files under <paramref name="directory"/> at <paramref name="revision"/>.</summary>
    /// <param name="revision">The commit, or <see cref="WorkingTree"/>.</param>
    /// <param name="directory">The directory, from the top level, or <c>.</c> for every file.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct);

    /// <summary>Where HEAD left <paramref name="reference"/>, or <c>null</c> when they share no commit.</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> MergeBaseAsync(string reference, CancellationToken ct);

    /// <summary>The diff of <c><paramref name="baseSha"/>...<paramref name="head"/></c>, without renames.</summary>
    /// <param name="baseSha">The PR's base.</param>
    /// <param name="head">The PR's head.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">git cannot diff them.</exception>
    Task<string> DiffAsync(string baseSha, string head, CancellationToken ct);

    /// <summary>
    /// What is reviewed again after <paramref name="sha"/> (<see cref="GitCli.ChangeSinceAsync"/>), oldest first:
    /// each commit with its diff, and each merge with its remerge-diff.
    /// </summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">git or the script failed.</exception>
    Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct);
}

/// <summary>A commit or merge reviewed again.</summary>
/// <param name="Commit">Its short sha.</param>
/// <param name="Subject">Its subject line.</param>
/// <param name="Diff">Its diff, or a merge's remerge-diff.</param>
internal sealed record Change(string Commit, string Subject, string Diff);
