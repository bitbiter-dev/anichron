namespace Anichron.Tools.Mutation;

/// <summary>The <c>mutation-changed</c> tool (<c>scripts/mutation-changed.sh</c>), <see cref="MutationChanged"/>.</summary>
internal static class MutationChangedTool
{
    /// <summary>Runs the tool in the repository it was started in, its runs' <c>TMPDIR</c>s under the system's.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => new MutationChanged(
            new MutationGitPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)), new MutationScripts(seams.Runner), seams.Output, seams.Log, Path.GetTempPath())
            .RunAsync(arguments, ct);
}
