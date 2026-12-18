namespace Anichron.Tools.Land;

internal static class Preflight
{
    /// <summary>The branch to land; refuses a detached HEAD, master and a dirty worktree.</summary>
    /// <param name="git">The worktree.</param>
    /// <exception cref="LandStopException">A refusal, exit code 2.</exception>
    public static async Task<string> BranchAsync(IGit git)
    {
        var branch = await git.BranchAsync() ?? throw new LandStopException("not on a branch", 2);
        if (branch == "master")
            throw new LandStopException("refusing to land master", 2);
        return await git.IsCleanAsync()
            ? branch
            : throw new LandStopException("the worktree has uncommitted or untracked files; commit them first", 2);
    }
}
