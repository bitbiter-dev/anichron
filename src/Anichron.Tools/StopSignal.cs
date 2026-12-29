using System.Runtime.InteropServices;

namespace Anichron.Tools;

/// <summary>
/// The first TERM, HUP or INT cancels <paramref name="stop"/>; a later one ends the process as the signal would. One
/// within a second of the first is the same stop: a terminal signals the whole process group, and the tool that started
/// this one passes the signal on.
/// </summary>
/// <param name="stop">The run's token source.</param>
/// <param name="clock">Times the signals.</param>
internal sealed class StopSignal(CancellationTokenSource stop, TimeProvider clock)
{
    private long first;

    /// <summary>The exit code of the first signal, as a shell gives a process it ended.</summary>
    public int ExitCode { get; private set; }

    public void Handle(PosixSignalContext context)
    {
        if (!stop.IsCancellationRequested)
        {
            first = clock.GetTimestamp();
            ExitCode = context.Signal switch
            {
                PosixSignal.SIGINT => 130,
                PosixSignal.SIGHUP => 129,
                _ => 143,
            };
        }

        context.Cancel = clock.GetElapsedTime(first) < TimeSpan.FromSeconds(1);
        stop.Cancel();
    }
}
