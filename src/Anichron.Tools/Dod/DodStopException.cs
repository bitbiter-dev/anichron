namespace Anichron.Tools.Dod;

/// <summary>Stops the tool with <paramref name="message"/> and <paramref name="exitCode"/>.</summary>
/// <param name="message">Why.</param>
/// <param name="exitCode">The tool's exit code.</param>
public sealed class DodStopException(string message, int exitCode = 1) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
