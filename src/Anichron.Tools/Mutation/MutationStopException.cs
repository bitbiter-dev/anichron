namespace Anichron.Tools.Mutation;

/// <summary>Ends <c>scripts/mutation-changed.sh</c> with <paramref name="message"/> on stderr.</summary>
/// <param name="message">Why it stops.</param>
/// <param name="exitCode">What it exits with.</param>
public sealed class MutationStopException(string message, int exitCode) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
