using Anichron.Tools.Dod;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Land;
using Anichron.Tools.Mutation;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Reports;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools;

/// <summary>The real or faked collaborators a tool runs against.</summary>
/// <param name="GitHub">GitHub, through <c>gh</c>.</param>
/// <param name="Git">The worktree the tool runs in.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads an environment variable.</param>
/// <param name="Runner">Starts the processes a tool runs itself.</param>
/// <param name="WorkingDirectory">Where the tool was started.</param>
/// <param name="Output">Its standard output.</param>
/// <param name="UiMutation">What the <c>ui-mutation</c> tool runs against.</param>
/// <param name="Console">The terminal a wizard reads keys from.</param>
/// <param name="SignalCode">The exit code of the signal that cancelled the run.</param>
/// <param name="EnterDirectory">Moves the process into a directory, out of a worktree it removes.</param>
internal sealed record ToolSeams(
    IGitHub GitHub,
    IGit Git,
    TimeProvider Clock,
    Func<string, string?> Environment,
    IProcessRunner Runner,
    string WorkingDirectory,
    TextWriter Output,
    UiMutationSeams UiMutation,
    IConsole Console,
    Func<int> SignalCode,
    Action<string> EnterDirectory);

internal static class ToolCommand
{
    private const string landUsage = "usage: scripts/land.sh (from the worktree of the branch to land)";

    /// <summary>Runs the tool <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The tool's name, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="log">Where its messages go.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, TextWriter log, CancellationToken ct)
    {
        try
        {
            return arguments switch
            {
                ["land", "--preflight"] => await PreflightAsync(seams, ct),
                ["land"] => await LandAsync(seams, log, ct),
                ["land", ..] => throw new LandStopException(landUsage, 2),
                ["mutation-changed", ..] => await new MutationChanged(
                    new MutationGitCli(seams.Runner, seams.WorkingDirectory), seams.Runner, seams.Output, log, Path.GetTempPath()).RunAsync([.. arguments.Skip(1)], ct),
                ["dod", ..] => await new DodTool(
                    new DodGitCli(seams.Runner, seams.WorkingDirectory),
                    new DodGhCli(seams.Runner, seams.WorkingDirectory),
                    seams.Output,
                    log).RunAsync([.. arguments.Skip(1)], ct),
                ["mutation-report", ..] => await new MutationReportCommand(seams.Runner, seams.WorkingDirectory, seams.Output, log)
                    .RunAsync([.. arguments.Skip(1)], ct),
                ["ui-mutation", ..] => await UiMutationCommand.RunAsync([.. arguments.Skip(1)], seams.UiMutation, seams.Output, log, ct),
                ["hands-on", ..] => await HandsOnCommand.RunAsync([.. arguments.Skip(1)], seams, log, ct),
                ["next-work", ..] => await NextWorkCommand.RunAsync([.. arguments.Skip(1)], seams.Runner, seams.WorkingDirectory, seams.Output, ct),
                _ => Usage(log),
            };
        }
        catch (LandStopException stop)
        {
            await log.WriteLineAsync($"land: {stop.Message}".AsMemory(), CancellationToken.None);
            return stop.ExitCode;
        }
        catch (ToolStopException stop)
        {
            await log.WriteLineAsync($"{arguments[0]}: {stop.Message.Replace("\n", Environment.NewLine, StringComparison.Ordinal)}".AsMemory(), CancellationToken.None);
            return stop.ExitCode;
        }
    }

    private static async Task<int> PreflightAsync(ToolSeams seams, CancellationToken ct)
    {
        LandSettings.From(seams.Environment);
        var branch = await Preflight.BranchAsync(seams.Git);
        await Preflight.PullRequestAsync(seams.GitHub, seams.Git, branch, ct);
        return 0;
    }

    private static async Task<int> LandAsync(ToolSeams seams, TextWriter log, CancellationToken ct)
    {
        var settings = LandSettings.From(seams.Environment);
        var branch = await Preflight.BranchAsync(seams.Git);
        return await new Lander(seams.GitHub, seams.Git, seams.Clock, seams.EnterDirectory, settings, branch, log).LandAsync(ct);
    }

    private static int Usage(TextWriter log)
    {
        log.WriteLine("usage: Anichron.Tools land [--preflight] | mutation-changed [arguments] | mutation-report <command> [<argument>...] | ui-mutation <command> [<argument>...] | dod <arguments> | next-work [arguments] | hands-on [check]");
        return 2;
    }
}
