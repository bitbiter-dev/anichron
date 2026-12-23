namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>The UI's commits in a <see cref="GitRepositories"/> worktree.</summary>
internal static class UiCommits
{
    /// <summary>
    /// Commits the UI's setup, a logic file and a README in the worktree as <c>First</c>, then a change to the logic file
    /// as <c>Second</c>.
    /// </summary>
    /// <param name="repositories">The repositories whose worktree takes the commits.</param>
    public static Task<(string First, string Second)> CommitUiAsync(this GitRepositories repositories)
        => repositories.CommitTwiceAsync("src/Anichron.UI", "stryker.config.json");
}
