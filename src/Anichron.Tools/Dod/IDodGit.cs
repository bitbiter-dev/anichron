namespace Anichron.Tools.Dod;

/// <summary>The git reads the Definition of Done tool makes, in the worktree it runs in.</summary>
internal interface IDodGit
{
    Task<string> HeadAsync(CancellationToken ct);

    Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct);

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>, or <c>null</c> when it has none.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="path">The file, from the top level.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ShowAsync(string revision, string path, CancellationToken ct);

    /// <summary>The paths of the files under <paramref name="directory"/> at <paramref name="revision"/>.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="directory">The directory, from the top level, or <c>.</c> for every file.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct);

    /// <summary>Where HEAD left origin/master: the PR's base as this worktree knows it.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="DodStopException">They share no commit.</exception>
    Task<string> MergeBaseAsync(CancellationToken ct);

    /// <summary>The diff of <c><paramref name="baseSha"/>...<paramref name="head"/></c>, without renames.</summary>
    /// <param name="baseSha">The PR's base.</param>
    /// <param name="head">The PR's head.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="DodStopException">git cannot diff them.</exception>
    Task<string> DiffAsync(string baseSha, string head, CancellationToken ct);

    /// <summary>
    /// What <c>land.sh</c> counts as reviewed again after <paramref name="sha"/>, oldest first: each commit that is
    /// neither a merge nor on origin/master, with its diff, and each merge that differs from git's own
    /// (<c>scripts/merge-review.sh --resolved</c>), with its remerge-diff.
    /// </summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="DodStopException">git or the script failed.</exception>
    Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct);
}

/// <summary>A commit or merge reviewed again.</summary>
/// <param name="Commit">Its short sha.</param>
/// <param name="Subject">Its subject line.</param>
/// <param name="Diff">Its diff, or a merge's remerge-diff.</param>
internal sealed record Change(string Commit, string Subject, string Diff);
