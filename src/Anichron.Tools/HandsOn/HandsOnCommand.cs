using Anichron.Tools.Terminal;
using System.Globalization;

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
    private const string usage = "usage: scripts/hands-on.sh [check | floor | ask <check id>... | record <report> <id> <answeredAt> (<issue> | dropped <reason>)]";

    /// <summary>
    /// Runs the wizard, over the named checks alone with <c>ask</c>, or validates the checks with <c>check</c>, or prints <see cref="Floor.Read"/> with
    /// <c>floor</c>, or writes a finding's issue on its result with <c>record</c>; returns the exit code.
    /// </summary>
    /// <param name="arguments">What <c>scripts/hands-on.sh</c> was given.</param>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument it does not take, or the run failed.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
        => arguments switch
        {
            [] => WalkAsync(settings, seams, null, ct),
            ["ask", _, ..] => WalkAsync(settings, seams, [.. arguments.Skip(1)], ct),
            ["check"] => CheckAsync(settings.Checks, seams.Testbed, ct),
            ["floor"] => FloorAsync(settings, seams, ct),
            ["record", var report, var id, var answeredAt, var issue] => RecordAsync(report, id, answeredAt, IssueNumber(issue), null),
            ["record", var report, var id, var answeredAt, "dropped", var reason] => RecordAsync(report, id, answeredAt, null, Reason(reason)),
            _ => throw new ToolStopException(usage, 2),
        };

    private static Task<int> WalkAsync(HandsOnSettings settings, HandsOnSeams seams, IReadOnlyList<string>? named, CancellationToken ct)
        => Wizard.RunAsync(
            settings, new WizardSeams(Keys(seams.Console, seams.Output, seams.Clock), seams.Output, seams.Error, seams.Testbed, seams.Git, seams.Clock), named, ct);

    private static Task<int> RecordAsync(string report, string id, string answeredAt, int? issue, string? dropped)
    {
        RunReport.LoadNamed(report).Record(id, answeredAt, issue, dropped);
        return Task.FromResult(0);
    }

    private static int IssueNumber(string issue)
        => int.TryParse(issue, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : throw new ToolStopException($"not an issue number: {issue}", 2);

    private static string Reason(string reason)
        => string.IsNullOrWhiteSpace(reason) ? throw new ToolStopException("a dropped finding needs its reason", 2) : reason;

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
