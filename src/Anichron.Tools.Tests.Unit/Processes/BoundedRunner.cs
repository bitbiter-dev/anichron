using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

internal sealed class BoundedRunner : IProcessRunner
{
    private readonly ProcessRunner runner = new();

    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        => runner.RunAsync(fileName, arguments, workingDirectory, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);

    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
        => runner.RunAsync(fileName, arguments, workingDirectory, standardInput, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);

    public Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
        => runner.StreamAsync(fileName, arguments, workingDirectory, output, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);

    public Task<int> StreamAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct)
        => runner.StreamAsync(fileName, arguments, workingDirectory, environment, output, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);

    public Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
        => runner.RunAttachedAsync(fileName, arguments, workingDirectory, environment, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);

    public Task<int> RunUntilItStopsAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
        => runner.RunUntilItStopsAsync(fileName, arguments, workingDirectory, environment, output, ct).WaitAsync(Timeline.DefaultSilenceLimit, CancellationToken.None);
}
