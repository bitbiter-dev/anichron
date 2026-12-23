namespace Anichron.Tools.UiMutation;

/// <summary>The <c>ui-mutation</c> tool, <see cref="UiMutationCommand"/>.</summary>
internal static class UiMutationTool
{
    /// <summary>Runs the tool against the checkout it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => UiMutationCommand.RunAsync(
            arguments,
            new UiMutationSeams(
                new RepositoryPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)), new ActionsPort(new GhCli(seams.Runner, seams.WorkingDirectory)), new UiScripts(seams.Runner)),
            seams.Output,
            seams.Log,
            ct);
}
