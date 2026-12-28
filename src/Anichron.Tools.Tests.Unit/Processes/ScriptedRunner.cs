using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>A process runner that answers each call from a script and records the calls; a cancelled call throws, as a killed process does.</summary>
/// <param name="answer">The result of each call.</param>
internal sealed class ScriptedRunner(Func<ScriptedRunner.Call, ProcessResult> answer) : IProcessRunner
{
    public List<Call> Calls { get; } = [];

    /// <summary>The variables each run that takes some was given, in order.</summary>
    public List<IReadOnlyDictionary<string, string>> Environments { get; } = [];

    /// <summary>How many runs were attached to this process's output.</summary>
    public int Attached { get; private set; }

    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        => RunAsync(fileName, arguments, workingDirectory, "", ct);

    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
    {
        var call = new Call(fileName, arguments, workingDirectory, standardInput);
        Calls.Add(call);
        return ct.IsCancellationRequested ? Task.FromCanceled<ProcessResult>(ct) : Task.FromResult(answer(call));
    }

    public async Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
    {
        var result = await RunAsync(fileName, arguments, workingDirectory, ct);
        await output.WriteAsync((result.StandardOutput + result.StandardError).AsMemory(), ct);
        return result.ExitCode;
    }

    public Task<int> StreamAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct)
    {
        Environments.Add(environment);
        return StreamAsync(fileName, arguments, workingDirectory, output, ct);
    }

    public async Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
    {
        Environments.Add(environment);
        Attached++;
        return (await RunAsync(fileName, arguments, workingDirectory, ct)).ExitCode;
    }

    public Task<int> RunUntilItStopsAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
        => StreamAsync(fileName, arguments, workingDirectory, environment, output ?? TextWriter.Null, ct);

    public static ProcessResult Ok(string output) => new(0, output, "");

    internal sealed record Call(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory, string StandardInput)
    {
        public string Line => string.Join(' ', [FileName, .. Arguments]);
    }
}
