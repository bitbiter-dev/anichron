using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;

namespace Anichron.Tools.Slots;

/// <summary>The <c>slots</c> tool (<c>scripts/slots.sh</c>), <see cref="SlotsBoard"/>.</summary>
internal static class SlotsTool
{
    /// <summary>The time between two boards.</summary>
    private static TimeSpan Refresh => TimeSpan.FromSeconds(2);

    /// <summary>Shows the board on this process's terminal.</summary>
    /// <param name="arguments">Its arguments: none, or <c>--watch</c>.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal; it ends the watch.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(arguments, seams, new SystemConsole(), new ProcessTable(seams.Runner), ct);

    /// <summary>Shows the board once, or with <c>--watch</c> again and again, on a terminal over the one before.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="console">The terminal.</param>
    /// <param name="processes">The machine's processes.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A usage error (exit 2).</exception>
    internal static async Task<int> RunAsync(
        IReadOnlyList<string> arguments, ToolSeams seams, IConsole console, IProcessTable processes, CancellationToken ct)
    {
        var watches = arguments switch
        {
            [] => false,
            ["--watch"] => true,
            _ => throw new ToolStopException("usage: scripts/slots.sh [--watch]", 2),
        };
        var git = new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log);
        var queues = new QueueReader(await git.CommonDirectoryAsync(ct), processes, seams.Clock);
        var display = new Display(seams.Ink, watches && !console.IsOutputRedirected ? () => console.Width : null);
        while (true)
        {
            var locks = new List<LockState>();
            foreach (var machineLock in (MachineLock[])[await HeavyLock.LockAsync(git, ct), await LightLock.LockAsync(git, ct), MachineLock.Land])
                locks.Add(new LockState(machineLock, await queues.ReadAsync(machineLock, ct)));
            await seams.Output.WriteAsync(display.Draw(SlotsBoard.Of(locks, seams.Clock.GetUtcNow(), seams.Ink)).AsMemory(), ct);
            if (!watches)
                return 0;
            await Task.Delay(Refresh, seams.Clock, ct);
        }
    }
}
