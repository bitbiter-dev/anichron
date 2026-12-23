namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>The UI's commits in a <see cref="GitRepositories"/> worktree.</summary>
internal static class UiCommits
{
    /// <summary>
    /// Commits the UI's setup, a logic file and a README in the worktree as <c>First</c>, then a change to the logic file
    /// as <c>Second</c>.
    /// </summary>
    /// <param name="repositories">The repositories whose worktree takes the commits.</param>
    public static async Task<(string First, string Second)> CommitUiAsync(this GitRepositories repositories)
    {
        repositories.Write("src/Anichron.UI/stryker.config.json", "{}\n");
        repositories.Write("src/Anichron.UI/package.json", "{}\n");
        repositories.Write("src/Anichron.UI/src/a.ts", "export const a = 1;\n");
        repositories.Write("src/Anichron.UI/.gitignore", "reports/\n");
        repositories.Write("README.md", "readme\n");
        var first = await repositories.CommitAllAsync("first");
        repositories.Write("src/Anichron.UI/src/a.ts", "export const a = 2;\n");
        return (first, await repositories.CommitAllAsync("second"));
    }
}
