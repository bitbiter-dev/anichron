namespace Anichron.Tools.Processes;

internal interface IProcessRunner
{
    /// <summary>Runs <paramref name="fileName"/> to its end on an empty input; cancelling kills it and its children.</summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct);

    /// <summary>Runs <paramref name="fileName"/> as the other overload does, with <paramref name="standardInput"/> as its input.</summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="standardInput">Its whole input.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct);

    /// <summary>
    /// Runs <paramref name="fileName"/> to its end on an empty input, writing its output and error to
    /// <paramref name="output"/> as they come, and returns its exit code.
    /// </summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="output">Where both its outputs go.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct);

    /// <summary>Runs <paramref name="fileName"/> as the other overload does, with <paramref name="environment"/>.</summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="environment">Variables set for it on top of this process's own.</param>
    /// <param name="output">Where both its outputs go.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<int> StreamAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct);

    /// <summary>
    /// Runs <paramref name="fileName"/> to its end on this process's own output and error, as
    /// <see cref="RunAsync(string, IReadOnlyList{string}, string, CancellationToken)"/> does otherwise, and returns its exit code.
    /// </summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="environment">Variables set for it on top of this process's own.</param>
    /// <param name="ct">Kills the process, then throws once it has exited.</param>
    Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct);

    /// <summary>
    /// Runs <paramref name="fileName"/> as the calls above do, but cancelling sends it TERM and leaves its children to it.
    /// </summary>
    /// <param name="fileName">The program, looked up on <c>PATH</c>.</param>
    /// <param name="arguments">Its arguments, each passed as is.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="environment">Variables set for it on top of this process's own.</param>
    /// <param name="output">Where both its outputs go, its input then empty, or <c>null</c> for this process's own.</param>
    /// <param name="ct">Asks the process to stop, then throws once it has exited.</param>
    Task<int> RunUntilItStopsAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct);
}

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
