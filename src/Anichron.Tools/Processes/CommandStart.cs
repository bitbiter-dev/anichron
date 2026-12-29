using System.ComponentModel;

namespace Anichron.Tools.Processes;

/// <summary>The start of a command that may not be installed.</summary>
internal static class CommandStart
{
    /// <summary>What a shell exits with when it cannot find a command.</summary>
    private const int notStarted = 127;

    /// <summary>Runs a program, or says that it cannot be started.</summary>
    /// <param name="program">Its name.</param>
    /// <param name="output">Where that is said.</param>
    /// <param name="run">Runs it.</param>
    /// <returns>Its exit code, or a shell's for a command it cannot find.</returns>
    public static async Task<int> RunAsync(string program, TextWriter output, Func<Task<int>> run)
    {
        try
        {
            return await run();
        }
        catch (Win32Exception error)
        {
            await output.WriteLineAsync($"cannot start {program}: {error.Message}".AsMemory(), CancellationToken.None);
            return notStarted;
        }
    }
}
