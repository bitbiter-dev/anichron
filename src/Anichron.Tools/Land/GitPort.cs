namespace Anichron.Tools.Land;

/// <summary><see cref="IGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class GitPort(GitCli git) : IGit
{
    public Task<string?> BranchAsync(CancellationToken ct) => git.BranchAsync(ct);

    public Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct) => git.IsDirtyAsync(paths, ct);

    public Task<string> HeadAsync(CancellationToken ct) => git.HeadAsync(ct);

    public Task<bool> FetchMasterAsync(CancellationToken ct) => git.FetchMasterAsync(ct);

    public Task<bool> MergeMasterAsync(CancellationToken ct) => git.MergeMasterAsync(ct);

    public Task<bool> MergesReviewedAsync(CancellationToken ct) => git.MergesReviewedAsync(ct);

    public Task<string?> RemoteHeadAsync(string branch, CancellationToken ct) => git.RemoteHeadAsync(branch, ct);

    public Task<bool> PushAsync(string branch, CancellationToken ct) => git.PushAsync(branch, ct);

    public Task<bool> MergesCleanlyAsync(string sha, CancellationToken ct) => git.MergesCleanlyAsync(sha, ct);

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => git.IsAncestorOfHeadAsync(sha, ct);

    public Task<string?> ShowAsync(string revision, string path, CancellationToken ct) => git.ShowAsync(revision, path, ct);

    public Task<ReviewedChange> ChangeSinceAsync(string sha, CancellationToken ct) => git.ChangeSinceAsync(sha, ct);

    public Task<string> TopLevelAsync(CancellationToken ct) => git.TopLevelAsync(ct);

    public Task<string> MainCheckoutAsync(CancellationToken ct) => git.MainCheckoutAsync(ct);

    public Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree, CancellationToken ct)
        => git.RemoveWorktreeAsync(mainCheckout, worktree, ct);

    public Task<bool> DeleteBranchAsync(string mainCheckout, string branch, CancellationToken ct) => git.DeleteBranchAsync(mainCheckout, branch, ct);

    public Task<bool> PruneAsync(string mainCheckout, CancellationToken ct) => git.PruneAsync(mainCheckout, ct);
}
