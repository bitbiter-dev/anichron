namespace Anichron.Tools.Mutation;

/// <summary>The git reads a mutation plan makes; paths and pathspecs are relative to the top level.</summary>
internal interface IMutationGit
{
    /// <summary>The top level of the repository the tool runs in.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It runs in none.</exception>
    Task<string> TopLevelAsync(CancellationToken ct);

    /// <summary>The merge-base of <paramref name="reference"/> and HEAD, or <c>null</c> when there is none.</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> MergeBaseAsync(string reference, CancellationToken ct);

    /// <summary>
    /// The paths matching <paramref name="pathspecs"/> that differ from <paramref name="mergeBase"/>, committed or not,
    /// or are untracked, sorted ordinally; a rename counts as both its paths.
    /// </summary>
    /// <param name="mergeBase">The commit compared with.</param>
    /// <param name="pathspecs">What git compares, exclusions included.</param>
    /// <param name="deleted">Whether a deleted path counts.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">git failed.</exception>
    Task<IReadOnlyList<string>> ChangedAsync(
        string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct);

    /// <summary>The file <paramref name="path"/> at <paramref name="commit"/>, or <c>null</c> when it has none.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="path">The file.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> ShowAsync(string commit, string path, CancellationToken ct);

    Task<bool> HasCommitAsync(string sha, CancellationToken ct);
}
