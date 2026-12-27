using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>The <c>release-wizard</c> tool (<c>scripts/release-wizard.sh</c>), <see cref="Wizard"/>.</summary>
internal static class ReleaseWizardTool
{
    /// <summary>Runs the tool on this process's terminal, in the checkout it was started in.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(arguments, seams, new SystemConsole(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ct);

    /// <summary>Runs the tool on <paramref name="console"/>, which must be a terminal: only a person can release.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="console">The terminal it reads keys from.</param>
    /// <param name="home">The maintainer's home folder.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument, or no terminal.</exception>
    internal static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, IConsole console, string home, CancellationToken ct)
    {
        if (arguments.Count > 0)
            throw new ToolStopException("usage: scripts/release-wizard.sh", 2);
        if (console.IsInputRedirected)
            throw new ToolStopException("only a person at a terminal can release");
        var root = seams.WorkingDirectory;
        await using var keys = await TerminalKeys.OpenAsync(console, seams.Output, seams.Clock);
        return await Wizard.RunAsync(
            home,
            new ReleaseSeams(
                keys,
                seams.Output,
                new ReleaseGitPort(new GitCli(seams.Runner, root, seams.Log), seams.Ink),
                new ReleaseGitHubPort(new GhCli(seams.Runner, root)),
                new ReleaseScripts(seams.Runner, root, seams.Output, seams.Ink),
                seams.Clock,
                seams.Ink),
            ct);
    }
}
