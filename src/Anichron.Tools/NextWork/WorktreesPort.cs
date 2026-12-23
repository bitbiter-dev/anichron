namespace Anichron.Tools.NextWork;

/// <summary><see cref="IWorktrees"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class WorktreesPort(GitCli git) : IWorktrees
{
    public Task<IReadOnlyList<string>> WorktreeBranchesAsync(CancellationToken ct) => git.WorktreeBranchesAsync(ct);
}
