using Anichron.Tools.Terminal;
using System.Globalization;

namespace Anichron.Tools.HandsOn;

/// <summary>What a hands-on run talks to.</summary>
/// <param name="Console">The terminal it reads keys from.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Error">Where failures go, each after the tool's name.</param>
/// <param name="Testbed">The running testbed.</param>
/// <param name="Git">The checkout.</param>
/// <param name="GitHub">The checkout's repository.</param>
/// <param name="Clock">Every timestamp and wait.</param>
/// <param name="Ink">Colours what it shows.</param>
/// <param name="Terminal">The kind of terminal, as <c>TERM</c> names it.</param>
internal sealed record HandsOnSeams(
    IConsole Console, TextWriter Output, TextWriter Error, ITestbed Testbed, IHandsOnGit Git, IHandsOnGitHub GitHub, TimeProvider Clock, Ink Ink, string? Terminal)
{
    /// <summary>Paints views in place where a person sits at a terminal that can, and colours only on one that can.</summary>
    public Display Display
        => new(Ink with { IsOn = Ink.IsOn && IsCapable }, IsCapable && !IsPiped ? () => Console.Width : null);

    private bool IsCapable => Terminal is not (null or "" or "dumb");

    private bool IsPiped => Console.IsInputRedirected || Console.IsOutputRedirected;
}

internal static class HandsOnCommand
{
    private const int openChecks = 3;

    private const string usage = "usage: scripts/hands-on.sh [check | floor | status [<commit>] | ask <check id>... | verify [<report>] [--all] | record <report> <id> <answeredAt> (<issue> | dropped <reason>)]";

    /// <summary>
    /// Runs the wizard, over the named checks alone with <c>ask</c> or a report's findings with <c>verify</c>; or validates
    /// the checks with <c>check</c>, prints <see cref="Floor.Read"/> with <c>floor</c> or a <see cref="BlockingStatus"/> with <c>status</c>, or writes a finding's issue on its
    /// result with <c>record</c>. Returns the exit code.
    /// </summary>
    /// <param name="arguments">What <c>scripts/hands-on.sh</c> was given.</param>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">An argument it does not take, or the run failed.</exception>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
        => arguments switch
        {
            [] => WalkAsync(settings, seams, new RunRequest(null), ct),
            ["ask", _, ..] => WalkAsync(settings, seams, new RunRequest([.. arguments.Skip(1)]), ct),
            ["verify"] => WalkAsync(settings, seams, new VerifyRequest(null, All: false), ct),
            ["verify", "--all"] => WalkAsync(settings, seams, new VerifyRequest(null, All: true), ct),
            ["verify", var report] => WalkAsync(settings, seams, new VerifyRequest(report, All: false), ct),
            ["verify", var report, "--all"] => WalkAsync(settings, seams, new VerifyRequest(report, All: true), ct),
            ["check"] => CheckAsync(settings.Checks, seams.Testbed, ct),
            ["floor"] => FloorAsync(settings, seams, ct),
            ["status"] => MasterStatusAsync(settings, seams, ct),
            ["status", var commit] => StatusAsync(commit, settings, seams, ct),
            ["record", var report, var id, var answeredAt, var issue] => RecordAsync(report, id, answeredAt, IssueNumber(issue), null),
            ["record", var report, var id, var answeredAt, "dropped", var reason] => RecordAsync(report, id, answeredAt, null, Reason(reason)),
            _ => throw new ToolStopException(usage, 2),
        };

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

    private static async Task<int> MasterStatusAsync(HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
        => await seams.Git.FetchMasterAsync(ct)
            ? await StatusAsync(GitCli.OriginMaster, settings, seams, ct)
            : throw new ToolStopException("cannot fetch master");

    private static async Task<int> StatusAsync(string commit, HandsOnSettings settings, HandsOnSeams seams, CancellationToken ct)
    {
        var status = await BlockingStatus.ReadAsync(commit, new ReportFolder(settings.Reports), new CheckArchive(seams.Git), ct);
        await seams.Output.WriteAsync(status.Text.AsMemory(), ct);
        return status.HasPassed ? 0 : openChecks;
    }

    private static async Task<int> WalkAsync(HandsOnSettings settings, HandsOnSeams seams, IWizardRequest request, CancellationToken ct)
    {
        if (seams.Console.IsInputRedirected)
            return await RunAsync(new StreamKeys(seams.Console.In, seams.Output, seams.Clock));
        await using var keys = await TerminalKeys.OpenAsync(seams.Console, seams.Output, seams.Clock);
        return await RunAsync(keys);

        Task<int> RunAsync(IKeys keys)
            => Wizard.RunAsync(settings, new WizardSeams(keys, seams.Output, seams.Error, seams.Testbed, seams.Git, seams.GitHub, seams.Clock, seams.Display), request, ct);
    }
}
