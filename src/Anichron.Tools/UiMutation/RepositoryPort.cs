namespace Anichron.Tools.UiMutation;

/// <summary><see cref="IRepository"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class RepositoryPort(GitCli git) : IRepository
{
    public Task<string> TopLevelAsync(CancellationToken ct) => git.TopLevelAsync(ct);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct) => git.MergeBaseAsync(reference, ct);

    public Task<IReadOnlyList<string>> ChangedAsync(string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
        => git.ChangedAsync(mergeBase, pathspecs, deleted, ct);

    public Task<bool> HasCommitAsync(string sha, CancellationToken ct) => git.HasCommitAsync(sha, ct);

    public Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended, CancellationToken ct)
        => git.FingerprintAsync(commit, paths, appended, ct);

    public Task<string?> ShowAsync(string commit, string path, CancellationToken ct) => git.ShowAsync(commit, path, ct);

    public Task<string?> WorkingTextAsync(string path, CancellationToken ct) => git.WorkingTextAsync(path, ct);

    public Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct) => git.IsDirtyAsync(paths, ct);

    public Task<string> HeadAsync(CancellationToken ct) => git.HeadAsync(ct);

    public Task<string> HeadTreeAsync(CancellationToken ct) => git.HeadTreeAsync(ct);

    public Task<bool> HasParentAsync(CancellationToken ct) => git.HasParentAsync(ct);

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => git.IsAncestorOfHeadAsync(sha, ct);

    public Task<int> DepthAsync(string sha, CancellationToken ct) => git.DepthAsync(sha, ct);

    public Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths, CancellationToken ct) => git.DiffersAsync(from, to, paths, ct);

    public Task<IReadOnlyList<string>> TrackedAsync(string path, CancellationToken ct) => git.TrackedAsync([path], ct);

    public Task<string> DiffFilesAsync(string before, string after, CancellationToken ct) => git.DiffFilesAsync(before, after, ct);
}
