namespace Anichron.Tools.Processes;

/// <summary>The machine's lock for checks that load it for a minute or so, beside <see cref="HeavyLock"/>.</summary>
internal static class LightLock
{
    /// <summary>The name of the tool that runs one command under it.</summary>
    public const string Tool = "light-turn";

    private const string name = "light";

    /// <summary>How the tool's lines start that say a command waits for the lock.</summary>
    public static string Waits => TurnTool.Waits(Tool, name);

    /// <summary>The tool's line that says a command that waited has the lock.</summary>
    public static string Taken => TurnTool.Taken(Tool, name);

    /// <summary>The lock, held by as many commands at once as this clone's git config sets, one unless it does.</summary>
    /// <param name="git">Reads the setting, which every worktree of the clone shares.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The setting is no whole number of at least 1.</exception>
    public static async Task<MachineLock> LockAsync(GitCli git, CancellationToken ct)
        => await MachineLock.ConfiguredAsync(git, name, "anichron.lightSlots", 1, ct) with { Poll = TimeSpan.FromSeconds(1) };

    /// <summary>
    /// Runs <paramref name="command"/> once it has the lock, and returns its exit code. The tool that waits is a process
    /// of its own, so that one process can run several at once.
    /// </summary>
    /// <param name="runner">Starts it.</param>
    /// <param name="text">What others waiting read it as.</param>
    /// <param name="command">The program and its arguments.</param>
    /// <param name="workingDirectory">The directory it runs in, in the checkout.</param>
    /// <param name="output">Where both its outputs go as they come, after the tool's own lines.</param>
    /// <param name="ct">Has the tool end the command and leave the queue.</param>
    public static Task<int> RunAsync(
        IProcessRunner runner, string text, IReadOnlyList<string> command, string workingDirectory, TextWriter output, CancellationToken ct)
        => runner.RunUntilItStopsAsync(TurnTool.Program, TurnTool.Call(Tool, [text, .. command]), workingDirectory, new Dictionary<string, string>(), output, ct);
}
