namespace Anichron.Tools.Mutation;

/// <summary><see cref="IMutationGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class MutationGitPort(GitCli git) : IMutationGit
{
    public Task<string> TopLevelAsync(CancellationToken ct) => git.TopLevelAsync(ct);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct) => git.MergeBaseAsync(reference, ct);

    public Task<IReadOnlyList<string>> ChangedAsync(string commit, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
        => git.ChangedAsync(commit, pathspecs, deleted, ct);

    public Task<string?> ShowAsync(string commit, string path, CancellationToken ct) => git.ShowAsync(commit, path, ct);

    public Task<IReadOnlyList<string>> TrackedAsync(IReadOnlyList<string> pathspecs, CancellationToken ct) => git.TrackedAsync(pathspecs, ct);

    public Task<bool> HasCommitAsync(string sha, CancellationToken ct) => git.HasCommitAsync(sha, ct);
}
