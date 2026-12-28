using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>A command run under the machine's one heavy lock, by the <c>heavy-turn</c> tool.</summary>
internal static class HeavyLock
{
    /// <summary>The tool's name.</summary>
    public const string Tool = "heavy-turn";

    private const string name = "heavy";

    /// <summary>The argument of each kind of turn.</summary>
    public static IReadOnlyList<(string Argument, TurnKind Kind)> Kinds => [("short", TurnKind.Short), ("sweep", TurnKind.Sweep)];

    /// <summary>The lock, held by as many commands at once as this clone's git config sets, two unless it does.</summary>
    /// <param name="git">Reads the setting, which every worktree of the clone shares.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The setting is no whole number of at least 1.</exception>
    public static async Task<MachineLock> LockAsync(GitCli git, CancellationToken ct)
    {
        const string setting = "anichron.heavySlots";
        if (await git.SettingAsync(setting, ct) is not { } value)
            return Of(2);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) && slots > 0
            ? Of(slots)
            : throw new ToolStopException($"{setting} in the git config is \"{value}\", not a whole number of at least 1");
    }

    /// <summary>The lock, held by <paramref name="slots"/> commands at once.</summary>
    /// <param name="slots">How many.</param>
    public static MachineLock Of(int slots) => new(name, slots);

    /// <summary>How the tool's lines start that say a command waits for the lock.</summary>
    public static string Waits => $"{Tool}: {WaitingLine.Start(name)}";

    /// <summary>The tool's line that says a command that waited has the lock.</summary>
    public static string Taken => $"{Tool}: {WaitingLine.End(name)}";

    /// <summary>
    /// Runs <paramref name="command"/> once it has the lock, and returns its exit code. The tool that waits is a
    /// process of its own.
    /// </summary>
    /// <param name="runner">Starts it.</param>
    /// <param name="kind">How long the command takes.</param>
    /// <param name="command">The program and its arguments.</param>
    /// <param name="workingDirectory">The directory it runs in, in the checkout.</param>
    /// <param name="environment">Variables set for it on top of this process's own.</param>
    /// <param name="output">Where both its outputs go as they come, or <c>null</c> for this process's own.</param>
    /// <param name="ct">Kills it.</param>
    public static Task<int> RunAsync(
        IProcessRunner runner,
        TurnKind kind,
        IReadOnlyList<string> command,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
    {
        const string dotnet = "dotnet";
        string[] arguments = [Path.Combine(AppContext.BaseDirectory, "Anichron.Tools.dll"), Tool, .. Kinds.Where(known => known.Kind == kind).Select(known => known.Argument), .. command];
        return output is null
            ? runner.RunAttachedAsync(dotnet, arguments, workingDirectory, environment, ct)
            : runner.StreamAsync(dotnet, arguments, workingDirectory, environment, output, ct);
    }

    /// <summary>The directory that holds a ticket, a symlink with a number for a name, of each command that has the lock or waits for it.</summary>
    /// <param name="commonDirectory">The common git directory.</param>
    public static string QueueIn(string commonDirectory) => LockDirectory.QueueIn(LockQueue.LocksIn(commonDirectory), name);
}
