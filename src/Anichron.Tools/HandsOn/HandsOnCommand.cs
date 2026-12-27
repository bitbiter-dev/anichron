using Anichron.Tools.Terminal;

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
    /// <summary>
    /// Runs the wizard, or validates the checks file with <c>check</c>, or prints <see cref="Floor.Read"/> with
    /// <c>floor</c>; returns the exit code.
    /// </summary>
    /// <param name="arguments">What <c>scripts/hands-on.sh</c> was given.</param>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument it does not take, or the run failed.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
        => arguments switch
        {
            [] => Wizard.RunAsync(
                settings, new WizardSeams(Keys(seams.Console, seams.Output, seams.Clock), seams.Output, seams.Error, seams.Testbed, seams.Git, seams.Clock), ct),
            ["check"] => CheckAsync(settings.Checks, seams.Testbed, ct),
            ["floor"] => FloorAsync(settings, seams, ct),
            _ => throw new ToolStopException("usage: scripts/hands-on.sh [check | floor]", 2),
        };

    private static async Task<int> CheckAsync(string checks, ITestbed testbed, CancellationToken ct)
    {
        await Checks.ReadAsync(checks, testbed, ct);
        return 0;
    }

    private static async Task<int> FloorAsync(HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
    {
        var checklist = await Checks.ReadAsync(settings.Checks, seams.Testbed, ct);
        await seams.Output.WriteLineAsync(Floor.Read(checklist.Areas, new ReportFolder(settings.Reports)).AsMemory(), ct);
        return 0;
    }

    private static IKeys Keys(IConsole console, TextWriter output, TimeProvider clock)
    {
        if (console.IsInputRedirected)
            return new StreamKeys(console.In, clock);
        return new TerminalKeys(console, output, clock);
    }
}
