using Anichron.Tools.Processes;

namespace Anichron.Tools.HeavyTurn;

/// <summary>
/// The <c>heavy-turn</c> tool: <c>short|sweep &lt;command&gt; [&lt;argument&gt;...]</c> runs a command once it has the
/// heavy lock, for <see cref="HeavyLock.RunAsync"/>.
/// </summary>
internal static class HeavyTurnTool
{
    /// <summary>Runs the command in the directory the tool was started in, on its output, and returns its exit code.</summary>
    /// <param name="arguments">The kind of turn, then the command.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal: ends the command, then leaves the queue.</param>
    /// <exception cref="ToolStopException">A usage error, exit code 2.</exception>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
    {
        string[] command = [.. arguments.Skip(1)];
        if (HeavyLock.Kinds.Where(known => arguments.Take(1).Contains(known.Argument)).ToList() is not [var turn] || command.Length == 0)
            throw new ToolStopException($"usage: {HeavyLock.Tool} {string.Join('|', HeavyLock.Kinds.Select(known => known.Argument))} <command> [<argument>...]", 2);
        var callerGone = ParentProcess.WatchGone();
        var heavy = await HeavyLock.LockAsync(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log), ct);
        var queue = await LockQueue.OpenAsync(heavy, seams, callerGone, ParentProcess.Id(), ct);
        return await queue.RunAsync(
            turn.Kind,
            string.Join(' ', command),
            token => seams.Runner.RunAttachedAsync(command[0], command[1..], seams.WorkingDirectory, new Dictionary<string, string>(), token),
            ct);
    }
}
