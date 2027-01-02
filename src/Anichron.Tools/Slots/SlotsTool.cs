using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;

namespace Anichron.Tools.Slots;

/// <summary>The <c>slots</c> tool (<c>scripts/slots.sh</c>), <see cref="SlotsBoard"/>.</summary>
internal static class SlotsTool
{
    /// <summary>The time between two boards.</summary>
    private static TimeSpan Refresh => TimeSpan.FromSeconds(2);

    /// <summary>Shows the board on this process's terminal.</summary>
    /// <param name="arguments">Its arguments: none, <c>--watch</c>, <c>--skips-queue</c> or <c>--since</c>.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal; it ends the watch.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(arguments, seams, new SystemConsole(), new ProcessTable(seams.Runner), ct);

    /// <summary>
    /// Shows the board once, or with <c>--watch</c> again and again, on a terminal over the one before. With
    /// <c>--skips-queue</c> it says instead whether the checkout's work goes first (<see cref="SkipsQueueLabel"/>), and
    /// returns 0 when it does, otherwise 1. With <c>--since</c> it prints when that work began (<see cref="WorkPlace"/>),
    /// or nothing when it has no place.
    /// </summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="console">The terminal.</param>
    /// <param name="processes">The machine's processes.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A usage error (exit 2).</exception>
    internal static async Task<int> RunAsync(
        IReadOnlyList<string> arguments, ToolSeams seams, IConsole console, IProcessTable processes, CancellationToken ct)
    {
        var git = new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log);
        return arguments switch
        {
            [] => await ShowAsync(false, git, seams, console, processes, ct),
            ["--watch"] => await ShowAsync(true, git, seams, console, processes, ct),
            ["--skips-queue"] => await SayLabelAsync(git, seams, ct),
            ["--since"] => await SaySinceAsync(git, seams, ct),
            _ => throw new ToolStopException("usage: scripts/slots.sh [--watch | --skips-queue | --since]", 2),
        };
    }

    private static async Task<int> SayLabelAsync(GitCli git, ToolSeams seams, CancellationToken ct)
    {
        var reading = await new SkipsQueueLabel(git, new GhCli(seams.Runner, seams.WorkingDirectory), seams.Clock).ReadAsync(ct);
        await seams.Output.WriteLineAsync((reading.Says + reading.Reason).AsMemory(), ct);
        return reading.Labelled ? 0 : 1;
    }

    private static async Task<int> SaySinceAsync(GitCli git, ToolSeams seams, CancellationToken ct)
    {
        if (await new WorkPlace(git, seams.Clock, seams.Say).SinceAsync(ct) is { } since)
            await seams.Output.WriteLineAsync(WorkPlace.Text(since).AsMemory(), ct);
        return 0;
    }

    /// <summary>
    /// What the clone's own runner says, or <c>null</c> when the board shows no such runner or it has no program for that. A watch asks it in the
    /// background, so that no board waits for an answer.
    /// </summary>
    /// <param name="watches">Whether the board is shown again and again.</param>
    /// <param name="git">Reads the setting.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    private static async Task<RunnerStatus?> StatusAsync(bool watches, GitCli git, ToolSeams seams, CancellationToken ct)
    {
        if ((await MachineLock.RemoteAsync(git, ct)).Slots == 0 || await git.SettingAsync(RunnerStatus.Setting, ct) is not { Length: > 0 } program)
            return null;
        var status = new RunnerStatus(seams.Runner, program, seams.WorkingDirectory, seams.Clock);
        if (watches)
            _ = status.FollowAsync(ct);
        else
            await status.AskAsync(ct);
        return status;
    }

    private static async Task<int> ShowAsync(
        bool watches, GitCli git, ToolSeams seams, IConsole console, IProcessTable processes, CancellationToken ct)
    {
        var queues = new QueueReader(await git.CommonDirectoryAsync(ct), processes, seams.Clock);
        var display = new Display(seams.Ink, watches && !console.IsOutputRedirected ? () => console.Width : null);
        var status = await StatusAsync(watches, git, seams, ct);
        while (true)
        {
            var remote = await MachineLock.RemoteAsync(git, ct);
            LockState[] locks =
            [
                await StateAsync(await HeavyLock.LockAsync(git, ct)),
                .. remote.Slots == 0 ? Array.Empty<LockState>() : [(await StateAsync(remote)).AsServed(seams.Clock.GetUtcNow()) with { Status = status?.Says ?? [] }],
                await StateAsync(await LightLock.LockAsync(git, ct)),
                await StateAsync(MachineLock.Land),
            ];
            await seams.Output.WriteAsync(display.Draw(SlotsBoard.Of(locks, seams.Clock.GetUtcNow(), seams.Ink)).AsMemory(), ct);
            if (!watches)
                return 0;
            await Task.Delay(Refresh, seams.Clock, ct);
        }

        async Task<LockState> StateAsync(MachineLock machineLock) => new(machineLock, await queues.ReadAsync(machineLock, ct));
    }
}
