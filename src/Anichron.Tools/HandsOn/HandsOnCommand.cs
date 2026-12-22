namespace Anichron.Tools.HandsOn;

/// <summary>What a hands-on run talks to.</summary>
/// <param name="Console">The terminal it reads keys from.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Error">Where failures go, each after the tool's name.</param>
/// <param name="Testbed">The running testbed.</param>
/// <param name="Git">The checkout.</param>
/// <param name="Clock">Every timestamp and wait.</param>
internal sealed record HandsOnSeams(IConsole Console, TextWriter Output, TextWriter Error, ITestbed Testbed, IHandsOnGit Git, TimeProvider Clock);

internal static class HandsOnCommand
{
    /// <summary>Runs the wizard, or with <c>check</c> validates the checks file; returns the exit code.</summary>
    /// <param name="arguments">What <c>scripts/hands-on.sh</c> was given.</param>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument it does not take, or the run failed.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
    {
        Wizard Wizard(IKeys keys) => new(settings, new WizardSeams(keys, seams.Output, seams.Error, seams.Testbed, seams.Git, seams.Clock));
        return arguments switch
        {
            [] => Wizard(Keys(seams.Console, seams.Clock)).RunAsync(ct),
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
