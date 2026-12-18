namespace Anichron.Tools;

/// <summary>Ends a tool's run with <paramref name="reason"/> and its exit code.</summary>
/// <param name="reason">Said as the last line.</param>
/// <param name="exitCode">The process's exit code.</param>
public sealed class ToolStopException(string reason, int exitCode = 1) : Exception(reason)
{
    public int ExitCode { get; } = exitCode;
}
