namespace Anichron.Tools.Processes;

internal interface IProcessRunner
{
    /// <summary>Runs <paramref name="fileName"/> to its end; cancelling kills it and its children.</summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct);
}

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
