using Anichron.Tools.Processes;

namespace Anichron.Tools.Land;

/// <summary>Runs <paramref name="work"/>, which says each step, once it has the <c>land</c> lock, and leaves the queue last.</summary>
/// <param name="work">The landing.</param>
/// <param name="ct">A signal; it ends the wait, and the landing as the landing takes it.</param>
internal delegate Task<int> InLandTurn(Func<NoteStep, CancellationToken, Task<int>> work, CancellationToken ct);

/// <summary>What landing runs against.</summary>
/// <param name="GitHub">GitHub, through <c>gh</c>, each call within a limit.</param>
/// <param name="Git">The worktree being landed, each call on origin within a limit.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads the <c>LAND_*</c> settings.</param>
/// <param name="EnterDirectory">Moves the process into a directory, out of a worktree it removes.</param>
/// <param name="InTurn">Holds the <c>land</c> lock.</param>
/// <param name="Say">Where land's own lines go, each after <c>land: </c>.</param>
/// <param name="Log">Where what git and <c>gh</c> printed goes.</param>
internal sealed record LandSeams(
    Func<CallLimit, IGitHub> GitHub, Func<CallLimit, IGit> Git, TimeProvider Clock, Func<string, string?> Environment, Action<string> EnterDirectory, InLandTurn InTurn, TextWriter Say,
    TextWriter Log);

/// <summary>The <c>land</c> tool (<c>scripts/land.sh</c>): <c>--preflight</c> refuses before queueing, no argument lands.</summary>
internal static class LandTool
{
    private const string usage = "usage: scripts/land.sh (from the worktree of the branch to land)";

    /// <summary>Runs the tool against the real GitHub, worktree and process.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(
            arguments,
            new LandSeams(
                limit => new GitHubPort(new GhCli(seams.Runner, seams.WorkingDirectory, limit)),
                limit => new GitPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log, limit)),
                seams.Clock,
                seams.Environment,
                Directory.SetCurrentDirectory,
                async (work, token) => await (await LockQueue.OpenAsync(MachineLock.Land, seams, callerGone: () => false, token))
                    .RunAsync(TurnKind.Short, $"scripts/land.sh in {seams.WorkingDirectory}", work, token),
                seams.Say,
                seams.Log),
            ct);

    /// <summary>Runs the tool against <paramref name="seams"/>.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A refusal, or not landed, with the exit code.</exception>
    internal static async Task<int> RunAsync(IReadOnlyList<string> arguments, LandSeams seams, CancellationToken ct)
    {
        var preflight = arguments switch
        {
            ["--preflight"] => true,
            [] => false,
            _ => throw new ToolStopException(usage, 2),
        };
        var settings = LandSettings.From(seams.Environment);
        var gitHub = seams.GitHub(new CallLimit(TimeSpan.FromSeconds(settings.Call), seams.Clock));
        var git = seams.Git(new CallLimit(TimeSpan.FromSeconds(settings.Git), seams.Clock));
        if (!preflight)
            return await seams.InTurn(LandAsync, ct);
        await Preflight.PullRequestAsync(gitHub, git, await Preflight.BranchAsync(git, ct), ct);
        return 0;

        async Task<int> LandAsync(NoteStep note, CancellationToken token)
        {
            var branch = await Preflight.BranchAsync(git, token);
            return await new Lander(gitHub, git, seams.Clock, seams.EnterDirectory, settings, branch, note, seams.Say, seams.Log).LandAsync(token);
        }
    }
}
