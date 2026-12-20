namespace Anichron.Tools;

/// <summary>Ends a tool's run with <paramref name="reason"/> and its exit code.</summary>
/// <param name="reason">Said as the last line.</param>
/// <param name="exitCode">The process's exit code.</param>
/// <param name="outlastsSignal">Whether <paramref name="exitCode"/> stands when a signal stopped the run.</param>
public class ToolStopException(string reason, int exitCode = 1, bool outlastsSignal = false) : Exception(reason)
{
    public int ExitCode { get; } = exitCode;

    public bool OutlastsSignal { get; } = outlastsSignal;
}
