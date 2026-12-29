namespace Anichron.Tools.Processes;

/// <summary>
/// What the tools share that run one command under a machine lock (<see cref="HeavyLock"/>, <see cref="LightLock"/>).
/// Each run is a process of its own, because a ticket names a process.
/// </summary>
internal static class TurnTool
{
    /// <summary>The program that runs them.</summary>
    public const string Program = "dotnet";

    /// <summary>The arguments of <see cref="Program"/> that start a tool of this build.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <param name="arguments">Its arguments.</param>
    public static string[] Call(string tool, IEnumerable<string> arguments) => [Path.Combine(AppContext.BaseDirectory, "Anichron.Tools.dll"), tool, .. arguments];

    /// <summary>How a tool's lines start that say a command waits for the lock.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <param name="lockName">The lock.</param>
    public static string Waits(string tool, string lockName) => $"{tool}: {WaitingLine.Start(lockName)}";

    /// <summary>A tool's line that says a command that waited has the lock.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <param name="lockName">The lock.</param>
    public static string Taken(string tool, string lockName) => $"{tool}: {WaitingLine.End(lockName)}";

    /// <summary>
    /// Runs a command once it has a lock, in the directory the tool was started in and on its output, and returns its
    /// exit code.
    /// </summary>
    /// <param name="readLock">Reads the lock's settings.</param>
    /// <param name="kind">How long the command takes.</param>
    /// <param name="text">What others waiting read it as.</param>
    /// <param name="command">The program and its arguments.</param>
    /// <param name="seams">What the tool runs against.</param>
    /// <param name="ct">A signal: ends the command, then leaves the queue.</param>
    public static async Task<int> RunAsync(
        Func<GitCli, CancellationToken, Task<MachineLock>> readLock, TurnKind kind, string text, IReadOnlyList<string> command, ToolSeams seams, CancellationToken ct)
    {
        var callerGone = ParentProcess.WatchGone();
        var machineLock = await readLock(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log), ct);
        var queue = await LockQueue.OpenAsync(machineLock, seams, callerGone, ParentProcess.Id(), ct);
        return await queue.RunAsync(
            kind,
            text,
            token => CommandStart.RunAsync(
                command[0],
                seams.Log,
                () => seams.Runner.RunAttachedAsync(command[0], [.. command.Skip(1)], seams.WorkingDirectory, new Dictionary<string, string>(), token)),
            ct);
    }
}
