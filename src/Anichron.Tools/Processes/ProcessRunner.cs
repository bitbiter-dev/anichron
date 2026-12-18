using System.Diagnostics;

namespace Anichron.Tools.Processes;

internal sealed class ProcessRunner : IProcessRunner
{
    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        => RunAsync(fileName, arguments, workingDirectory, "", ct);

    public async Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
    {
        using var process = Start(fileName, arguments, workingDirectory);
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        await using var kill = ct.Register(() => process.Kill(entireProcessTree: true));
        await process.StandardInput.WriteAsync(standardInput.AsMemory(), CancellationToken.None);
        process.StandardInput.Close();
        await process.WaitForExitAsync(CancellationToken.None);
        var result = new ProcessResult(process.ExitCode, await output, await error);
        ct.ThrowIfCancellationRequested();
        return result;
    }

    public async Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
    {
        using var process = Start(fileName, arguments, workingDirectory);
        process.StandardInput.Close();
        using var gate = new SemaphoreSlim(1);
        var copies = Task.WhenAll(CopyAsync(process.StandardOutput, output, gate), CopyAsync(process.StandardError, output, gate));
        await using var kill = ct.Register(() => process.Kill(entireProcessTree: true));
        await process.WaitForExitAsync(CancellationToken.None);
        await copies;
        ct.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    private static Process Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory)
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
        process.Start();
        return process;
    }

    private static async Task CopyAsync(StreamReader from, TextWriter to, SemaphoreSlim gate)
    {
        var buffer = new char[4096];
        int read;
        while ((read = await from.ReadAsync(buffer, CancellationToken.None)) > 0)
        {
            await gate.WaitAsync(CancellationToken.None);
            try
            {
                await to.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
