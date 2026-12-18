namespace Anichron.Tools.Land;

/// <summary>Ends a land run with <paramref name="reason"/> and its exit code.</summary>
/// <param name="reason">Said as the last line.</param>
/// <param name="exitCode">The process's exit code.</param>
public sealed class LandStopException(string reason, int exitCode = 1) : Exception(reason)
{
    public int ExitCode { get; } = exitCode;
}
