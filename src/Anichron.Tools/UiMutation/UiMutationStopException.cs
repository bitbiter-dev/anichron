namespace Anichron.Tools.UiMutation;

/// <summary>Ends a UI mutation command with <paramref name="reason"/> on stderr.</summary>
/// <param name="reason">Said as the last line.</param>
/// <param name="exitCode">The process's exit code.</param>
public sealed class UiMutationStopException(string reason, int exitCode = 1) : Exception(reason)
{
    public int ExitCode { get; } = exitCode;
}
