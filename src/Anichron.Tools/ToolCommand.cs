using Anichron.Tools.Dod;
using Anichron.Tools.Land;
using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools;

/// <summary>The real or faked collaborators a tool runs against.</summary>
/// <param name="Runner">Starts the processes a tool runs itself.</param>
/// <param name="WorkingDirectory">Where the tool was started.</param>
/// <param name="Output">Its standard output.</param>
/// <param name="Land">What the <c>land</c> tool runs against.</param>
/// <param name="UiMutation">What the <c>ui-mutation</c> tool runs against.</param>
internal sealed record ToolSeams(
    IProcessRunner Runner,
    string WorkingDirectory,
    TextWriter Output,
    LandSeams Land,
    UiMutationSeams UiMutation);

internal static class ToolCommand
{
    /// <summary>Runs the tool <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The tool's name, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="log">Where its messages go.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, TextWriter log, CancellationToken ct)
        => arguments switch
        {
            ["land", ..] => await LandTool.RunAsync([.. arguments.Skip(1)], seams.Land, log, ct),
            ["mutation-changed", ..] => await new MutationChanged(
                new MutationGitCli(seams.Runner, seams.WorkingDirectory), seams.Runner, seams.Output, log).RunAsync([.. arguments.Skip(1)], ct),
            ["dod", ..] => await new DodTool(
                new DodGitCli(seams.Runner, seams.WorkingDirectory),
                new DodGhCli(seams.Runner, seams.WorkingDirectory),
                seams.Output,
                log).RunAsync([.. arguments.Skip(1)], ct),
            ["ui-mutation", ..] => await UiMutationCommand.RunAsync([.. arguments.Skip(1)], seams.UiMutation, seams.Output, log),
            _ => Usage(log),
        };

    private static int Usage(TextWriter log)
    {
        log.WriteLine("usage: Anichron.Tools land [--preflight] | mutation-changed [arguments] | ui-mutation <command> [<argument>...] | dod <arguments>");
        return 2;
    }
}
