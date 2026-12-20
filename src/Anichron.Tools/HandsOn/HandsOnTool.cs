namespace Anichron.Tools.HandsOn;

/// <summary>The <c>hands-on</c> tool, <see cref="HandsOnCommand"/>.</summary>
internal static class HandsOnTool
{
    /// <summary>Runs the tool on this process's terminal, in the checkout it was started in.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => HandsOnCommand.RunAsync(arguments, seams, new SystemConsole(), new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log), ct);
}
