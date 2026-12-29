using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Mutation;

/// <summary>The <c>mutation-changed</c> tool (<c>scripts/mutation-changed.sh</c>): <see cref="MutationChanged"/>, or <see cref="MutationRetest"/> for <c>--retest</c>.</summary>
internal static class MutationChangedTool
{
    /// <summary>Runs the tool in the repository it was started in, its runs' <c>TMPDIR</c>s under the system's.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
    {
        var git = new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log);
        var checkout = new RunGitPort(git);
        return RunAsync(
            arguments,
            new MutationGitPort(git),
            checkout,
            new MutationScripts(seams.Runner),
            new RunRecorder(MutationRun.Backend, checkout, seams, ChildProcesses.ProcessorTime),
            HeavyLock.Expecting(seams),
            new Destinations(seams.Output, seams.Log, Path.GetTempPath()),
            ct);
    }

    public static Task<int> RunAsync(
        IReadOnlyList<string> arguments, IMutationGit git, IRunGit checkout, IMutationScripts scripts, RunRecorder recorder, ExpectTurns expect, Destinations to,
        CancellationToken ct)
    {
        var options = MutationOptions.Parse(arguments);
        var runner = new SweepRunner(scripts, recorder, expect, to.Output, to.Error, to.TemporaryRoot);
        return options.Retest
            ? new MutationRetest(git, checkout, scripts, runner, to.Output).RunAsync(options, ct)
            : new MutationChanged(git, checkout, scripts, runner, to.Output, to.Error).RunAsync(options, ct);
    }

    /// <summary>Where the tool writes.</summary>
    /// <param name="Output">Its plan, progress and results.</param>
    /// <param name="Error">Its notes and refusals.</param>
    /// <param name="TemporaryRoot">Its runs' temporary directories.</param>
    internal sealed record Destinations(TextWriter Output, TextWriter Error, string TemporaryRoot);
}
