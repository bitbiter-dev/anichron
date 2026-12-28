using System.Diagnostics;
using System.Globalization;

namespace Anichron.Tools.Processes;

internal sealed class ProcessRunner : IProcessRunner
{
    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        => RunAsync(fileName, arguments, workingDirectory, "", ct);

    public async Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
    {
        using var process = Start(fileName, arguments, workingDirectory, new Dictionary<string, string>());
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        await process.StandardInput.WriteAsync(standardInput.AsMemory(), CancellationToken.None);
        process.StandardInput.Close();
        await ExitAsync(process, ct);
        var result = new ProcessResult(process.ExitCode, await output, await error);
        ct.ThrowIfCancellationRequested();
        return result;
    }

    public Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
        => StreamAsync(fileName, arguments, workingDirectory, new Dictionary<string, string>(), output, ct);

    public async Task<int> StreamAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct)
    {
        using var process = Start(fileName, arguments, workingDirectory, environment);
        process.StandardInput.Close();
        var shared = TextWriter.Synchronized(output);
        var copies = Task.WhenAll(CopyAsync(process.StandardOutput, shared), CopyAsync(process.StandardError, shared));
        await ExitAsync(process, ct);
        await copies;
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    public async Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(fileName, arguments) { WorkingDirectory = workingDirectory };
        SetEnvironment(process, environment);
        process.Start();
        await ExitAsync(process, ct);
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    public async Task<int> RunUntilItStopsAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(fileName, arguments) { WorkingDirectory = workingDirectory };
        process.Start();
        await using (ct.Register(() => Process.Start("/bin/kill", ["-TERM", process.Id.ToString(CultureInfo.InvariantCulture)]).Dispose()))
            await process.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    private static void SetEnvironment(Process process, IReadOnlyDictionary<string, string> environment)
    {
        foreach (var (name, value) in environment)
            process.StartInfo.Environment[name] = value;
    }

    private static Process Start(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        SetEnvironment(process, environment);
        process.Start();
        return process;
    }

    private static async Task ExitAsync(Process process, CancellationToken ct)
    {
        await using (ct.Register(() => process.Kill(entireProcessTree: true)))
            await process.WaitForExitAsync(CancellationToken.None);
    }

    private static async Task CopyAsync(StreamReader from, TextWriter to)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await from.ReadAsync(buffer, CancellationToken.None)) > 0)
            await to.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None);
    }
}
