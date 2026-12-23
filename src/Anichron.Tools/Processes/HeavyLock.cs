namespace Anichron.Tools.Processes;

/// <summary>A command run under the machine's one heavy lock, <c>scripts/with-lock.sh</c>.</summary>
internal static class HeavyLock
{
    /// <summary>The script to start and its arguments, which run <paramref name="command"/> once it has the lock.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="command">The program and its arguments.</param>
    public static (string Script, IReadOnlyList<string> Arguments) Around(string root, IReadOnlyList<string> command)
        => (Path.Combine(root, "scripts", "with-lock.sh"), ["heavy", .. command]);
}
