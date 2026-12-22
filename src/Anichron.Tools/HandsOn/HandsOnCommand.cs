namespace Anichron.Tools.HandsOn;

internal static class HandsOnCommand
{
    /// <summary>Runs the wizard, or with <c>check</c> validates the checks file; returns the exit code.</summary>
    /// <param name="arguments">What <c>scripts/hands-on.sh</c> was given.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="console">The terminal it reads keys from.</param>
    /// <param name="git">The checkout.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument it does not take, or the run failed.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, IConsole console, IHandsOnGit git, CancellationToken ct)
    {
        var root = seams.WorkingDirectory;
        var settings = new HandsOnSettings(
            seams.Environment("HANDS_ON_CHECKS") ?? Path.Combine(root, "tools", "hands-on", "checks.json"),
            seams.Environment("HANDS_ON_REPORTS") ?? Path.Combine(root, "testbed", "reports"),
            seams.Environment("HANDS_ON_TICK"));
        var testbed = new TestbedCli(seams.Runner, seams.Environment("HANDS_ON_TESTBED") ?? Path.Combine(root, "scripts", "testbed.sh"), root);
        Wizard Wizard(IKeys keys) => new(settings, new WizardSeams(keys, seams.Output, seams.Say, testbed, git, seams.Clock));
        return arguments switch
        {
            [] => Wizard(Keys(console, seams.Clock)).RunAsync(ct),
            ["check"] => Wizard(new StreamKeys(TextReader.Null, seams.Clock)).CheckAsync(ct),
            _ => throw new ToolStopException("usage: scripts/hands-on.sh [check]", 2),
        };
    }

    private static IKeys Keys(IConsole console, TimeProvider clock)
    {
        if (console.IsInputRedirected)
            return new StreamKeys(console.In, clock);
        return new TerminalKeys(console, clock);
    }
}
