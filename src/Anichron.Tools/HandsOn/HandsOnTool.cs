using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>The <c>hands-on</c> tool, <see cref="HandsOnCommand"/>.</summary>
internal static class HandsOnTool
{
    /// <summary>Runs the tool on this process's terminal, in the checkout it was started in.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(
            arguments,
            seams,
            new SystemConsole(),
            new HandsOnGitPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)),
            new HandsOnGitHubPort(new GhCli(seams.Runner, seams.WorkingDirectory)),
            ct);

    /// <summary>
    /// Runs the tool on <paramref name="console"/>, its files and testbed script named by the environment or else found
    /// in the checkout.
    /// </summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="console">The terminal it reads keys from.</param>
    /// <param name="git">The checkout.</param>
    /// <param name="gitHub">Its repository.</param>
    /// <param name="ct">A signal.</param>
    internal static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, IConsole console, IHandsOnGit git, IHandsOnGitHub gitHub, CancellationToken ct)
    {
        var root = seams.WorkingDirectory;
        var settings = new HandsOnSettings(
            seams.Environment("HANDS_ON_CHECKS") ?? Path.Combine(root, "tools", "hands-on", "checks.json"),
            seams.Environment("HANDS_ON_REPORTS") ?? Path.Combine(root, "testbed", "reports"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            seams.Environment("HANDS_ON_TICK"));
        var testbed = new TestbedCli(seams.Runner, seams.Environment("HANDS_ON_TESTBED") ?? Path.Combine(root, "scripts", "testbed.sh"), root);
        return HandsOnCommand.RunAsync(arguments, settings, new HandsOnSeams(console, seams.Output, seams.Say, testbed, git, gitHub, seams.Clock, seams.Ink, seams.Environment("TERM")), ct);
    }
}
