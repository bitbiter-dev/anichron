using Anichron.Tools.Processes;

namespace Anichron.Tools.LightTurn;

/// <summary>
/// The <c>light-turn</c> tool: <c>&lt;text&gt; &lt;command&gt; [&lt;argument&gt;...]</c> runs a command once it has the
/// light lock, for <see cref="LightLock.RunAsync"/>. Others waiting read it as the text.
/// </summary>
internal static class LightTurnTool
{
    /// <summary>Runs the command in the directory the tool was started in, on its output, and returns its exit code.</summary>
    /// <param name="arguments">The text, then the command.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal: ends the command, then leaves the queue.</param>
    /// <exception cref="ToolStopException">A usage error, exit code 2.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => arguments is [var text, _, ..]
            ? TurnTool.RunAsync(LightLock.LockAsync, TurnKind.Short, text, [.. arguments.Skip(1)], seams, ct)
            : throw new ToolStopException($"usage: {LightLock.Tool} <text> <command> [<argument>...]", 2);
}
