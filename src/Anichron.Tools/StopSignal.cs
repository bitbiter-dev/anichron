using System.Runtime.InteropServices;

namespace Anichron.Tools;

/// <summary>The first TERM, HUP or INT cancels <paramref name="stop"/>; a second ends the process as the signal would.</summary>
/// <param name="stop">The run's token source.</param>
internal sealed class StopSignal(CancellationTokenSource stop)
{
    /// <summary>The exit code of the first signal, as a shell gives a process it ended.</summary>
    public int ExitCode { get; private set; }

    public void Handle(PosixSignalContext context)
    {
        if (!stop.IsCancellationRequested)
        {
            ExitCode = context.Signal switch
            {
                PosixSignal.SIGINT => 130,
                PosixSignal.SIGHUP => 129,
                _ => 143,
            };
        }

        context.Cancel = !stop.IsCancellationRequested;
        stop.Cancel();
    }
}
