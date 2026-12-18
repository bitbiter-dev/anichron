using Anichron.Tools.Land;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools;

/// <summary>The real or faked collaborators a tool runs against.</summary>
/// <param name="GitHub">GitHub, through <c>gh</c>.</param>
/// <param name="Git">The worktree the tool runs in.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads an environment variable.</param>
/// <param name="UiMutation">What the <c>ui-mutation</c> tool runs against.</param>
internal sealed record ToolSeams(
    IGitHub GitHub, IGit Git, TimeProvider Clock, Func<string, string?> Environment, UiMutationSeams UiMutation);

internal static class ToolCommand
{
    private const string landUsage = "usage: scripts/land.sh (from the worktree of the branch to land)";

    /// <summary>Runs the tool <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The tool's name, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="output">Its standard output.</param>
    /// <param name="log">Where its messages go.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> arguments, ToolSeams seams, TextWriter output, TextWriter log, CancellationToken ct)
    {
        try
        {
            return arguments switch
            {
                ["land", "--preflight"] => await PreflightAsync(seams),
                ["land"] => await LandAsync(seams, log, ct),
                ["land", ..] => throw new LandStopException(landUsage, 2),
                ["ui-mutation", ..] => await UiMutationCommand.RunAsync([.. arguments.Skip(1)], seams.UiMutation, output, log),
                _ => Usage(log),
            };
        }
        catch (LandStopException stop)
        {
            await log.WriteLineAsync($"land: {stop.Message}".AsMemory(), CancellationToken.None);
            return stop.ExitCode;
        }
    }

    private static async Task<int> PreflightAsync(ToolSeams seams)
    {
        LandSettings.From(seams.Environment);
        await Preflight.BranchAsync(seams.Git);
        return 0;
    }

    private static async Task<int> LandAsync(ToolSeams seams, TextWriter log, CancellationToken ct)
    {
        var settings = LandSettings.From(seams.Environment);
        var branch = await Preflight.BranchAsync(seams.Git);
        return await new Lander(seams.GitHub, seams.Git, seams.Clock, settings, branch, log).LandAsync(ct);
    }

    private static int Usage(TextWriter log)
    {
        log.WriteLine("usage: Anichron.Tools land [--preflight] | ui-mutation <command> [<argument>...]");
        return 2;
    }
}
