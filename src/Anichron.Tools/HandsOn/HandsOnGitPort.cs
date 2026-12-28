namespace Anichron.Tools.HandsOn;

/// <summary><see cref="IHandsOnGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class HandsOnGitPort(GitCli git) : IHandsOnGit
{
    public Task<bool> FetchMasterAsync(CancellationToken ct) => git.FetchMasterAsync(ct);

    public Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct) => git.CommitsBehindMasterAsync(revision, ct);

    public Task<bool> HasCommitAsync(string revision, string commit, CancellationToken ct) => git.IsAncestorAsync(commit, revision, ct);
}
