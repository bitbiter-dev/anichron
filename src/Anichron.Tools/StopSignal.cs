using System.Runtime.InteropServices;

namespace Anichron.Tools;

/// <summary>The first TERM, HUP or INT cancels <paramref name="stop"/>; a second ends the process as the signal would.</summary>
/// <param name="stop">The run's token source.</param>
internal sealed class StopSignal(CancellationTokenSource stop)
{
    public void Handle(PosixSignalContext context)
    {
        context.Cancel = !stop.IsCancellationRequested;
        stop.Cancel();
    }
}
