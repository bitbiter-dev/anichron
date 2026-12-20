namespace Anichron.Tools.NextWork;

/// <summary>The checkout's worktrees.</summary>
internal interface IWorktrees
{
    /// <summary>The branch of each worktree that has one.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> WorktreeBranchesAsync(CancellationToken ct);
}
