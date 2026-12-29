using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.UiMutation;

/// <summary>The <c>ui-mutation</c> tool, <see cref="UiMutationCommand"/>.</summary>
internal static class UiMutationTool
{
    /// <summary>Runs the tool against the checkout it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
    {
        var git = new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log);
        return UiMutationCommand.RunAsync(
            arguments,
            new UiMutationSeams(
                new RepositoryPort(git),
                new ActionsPort(new GhCli(seams.Runner, seams.WorkingDirectory)),
                new UiScripts(seams.Runner),
                new RunRecorder(MutationRun.Ui, new RunGitPort(git), seams, ChildProcesses.ProcessorTime),
                HeavyLock.Expecting(seams)),
            seams.Output,
            seams.Log,
            ct);
    }
}
