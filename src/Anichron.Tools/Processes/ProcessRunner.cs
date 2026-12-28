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
        await ExitAsync(process, Kill, ct);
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
        return await EndAsync(process, output, Kill, ct);
    }

    public async Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
    {
        using var process = StartAttached(fileName, arguments, workingDirectory, environment);
        return await EndAsync(process, null, Kill, ct);
    }

    public async Task<int> RunUntilItStopsAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
    {
        using var process = output is null
            ? StartAttached(fileName, arguments, workingDirectory, environment)
            : Start(fileName, arguments, workingDirectory, environment);
        return await EndAsync(process, output, Terminate, ct);
    }

    private static void Kill(Process process) => process.Kill(entireProcessTree: true);

    private static void Terminate(Process process)
        => Process.Start("/bin/kill", ["-TERM", process.Id.ToString(CultureInfo.InvariantCulture)]).Dispose();

    /// <summary>Waits for <paramref name="process"/> to end and for the last of its output, and returns its exit code.</summary>
    /// <param name="process">A started process.</param>
    /// <param name="output">Where its redirected outputs go, or <c>null</c> when it has this process's own.</param>
    /// <param name="stop">Ends it.</param>
    /// <param name="ct">Calls <paramref name="stop"/>, then throws once the process has exited.</param>
    private static async Task<int> EndAsync(Process process, TextWriter? output, Action<Process> stop, CancellationToken ct)
    {
        var copies = output is null ? Task.CompletedTask : CopyBothAsync(process, TextWriter.Synchronized(output));
        await ExitAsync(process, stop, ct);
        await copies;
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    private static Task CopyBothAsync(Process process, TextWriter output)
    {
        process.StandardInput.Close();
        return Task.WhenAll(CopyAsync(process.StandardOutput, output), CopyAsync(process.StandardError, output));
    }

    private static Process StartAttached(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment)
    {
        var process = new Process { StartInfo = new ProcessStartInfo(fileName, arguments) { WorkingDirectory = workingDirectory } };
        SetEnvironment(process, environment);
        process.Start();
        return process;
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

    private static async Task ExitAsync(Process process, Action<Process> stop, CancellationToken ct)
    {
        await using (ct.Register(() => stop(process)))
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
