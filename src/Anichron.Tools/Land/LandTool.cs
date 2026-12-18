namespace Anichron.Tools.Land;

/// <summary>The real or faked collaborators landing runs against.</summary>
/// <param name="GitHub">GitHub, through <c>gh</c>.</param>
/// <param name="Git">The worktree being landed.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads an environment variable.</param>
/// <param name="EnterDirectory">Moves the process into a directory, out of the worktree it removes.</param>
internal sealed record LandSeams(
    IGitHub GitHub, IGit Git, TimeProvider Clock, Func<string, string?> Environment, Action<string> EnterDirectory);

/// <summary>The <c>land</c> tool (<c>scripts/land.sh</c>): <c>--preflight</c>, or landing the branch.</summary>
internal static class LandTool
{
    private const string usage = "usage: scripts/land.sh (from the worktree of the branch to land)";

    /// <summary>Runs <paramref name="arguments"/>, and returns the exit code.</summary>
    /// <param name="arguments">The tool's arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="log">Where its messages go.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, LandSeams seams, TextWriter log, CancellationToken ct)
    {
        try
        {
            return arguments switch
            {
                ["--preflight"] => await PreflightAsync(seams, ct),
                [] => await LandAsync(seams, log, ct),
                _ => throw new LandStopException(usage, 2),
            };
        }
        catch (LandStopException stop)
        {
            await log.WriteLineAsync($"land: {stop.Message}".AsMemory(), CancellationToken.None);
            return stop.ExitCode;
        }
    }

    private static async Task<int> PreflightAsync(LandSeams seams, CancellationToken ct)
    {
        LandSettings.From(seams.Environment);
        var branch = await Preflight.BranchAsync(seams.Git);
        await Preflight.PullRequestAsync(seams.GitHub, seams.Git, branch, ct);
        return 0;
    }

    private static async Task<int> LandAsync(LandSeams seams, TextWriter log, CancellationToken ct)
    {
        var settings = LandSettings.From(seams.Environment);
        var branch = await Preflight.BranchAsync(seams.Git);
        return await new Lander(seams, settings, branch, log).LandAsync(ct);
    }
}
