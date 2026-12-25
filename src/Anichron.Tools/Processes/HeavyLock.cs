namespace Anichron.Tools.Processes;

/// <summary>A command run under the machine's one heavy lock, <c>scripts/with-lock.sh</c>.</summary>
internal static class HeavyLock
{
    /// <summary>How the script's lines start that say a command waits for the lock.</summary>
    public const string Waits = $"with-lock: waiting for the {name} lock";

    /// <summary>The script's line that says a command that waited has the lock.</summary>
    public const string Taken = $"with-lock: took the {name} lock";

    private const string name = "heavy";

    /// <summary>Runs <paramref name="command"/> once it has the lock, and returns its exit code.</summary>
    /// <param name="runner">Starts it.</param>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="command">The program and its arguments.</param>
    /// <param name="workingDirectory">The directory it runs in.</param>
    /// <param name="environment">Variables set for it on top of this process's own.</param>
    /// <param name="output">Where both its outputs go as they come, or <c>null</c> for this process's own.</param>
    /// <param name="ct">Kills it.</param>
    public static Task<int> RunAsync(
        IProcessRunner runner,
        string root,
        IReadOnlyList<string> command,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
    {
        var script = Path.Combine(root, "scripts", "with-lock.sh");
        string[] arguments = [name, .. command];
        return output is null
            ? runner.RunAttachedAsync(script, arguments, workingDirectory, environment, ct)
            : runner.StreamAsync(script, arguments, workingDirectory, environment, output, ct);
    }

    /// <summary>The directory that holds a ticket, a symlink with a number for a name, of each command that has the lock or waits for it.</summary>
    /// <param name="commonDirectory">The common git directory.</param>
    public static string QueueIn(string commonDirectory) => Path.Combine(commonDirectory, "anichron-locks", $"{name}.queue");
}
