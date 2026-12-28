using Anichron.Tools.Terminal;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>Where the wizard reads and writes, and its timer's tick.</summary>
/// <param name="Checks">The index of the checks.</param>
/// <param name="Reports">The reports folder.</param>
/// <param name="Home">The home folder a leading <c>~</c> of a dragged-in path stands for.</param>
/// <param name="Tick">The timer's tick in seconds, as given.</param>
internal sealed record HandsOnSettings(string Checks, string Reports, string Home, string? Tick);

/// <summary>The terminal and testbed a run talks to.</summary>
/// <param name="Keys">The maintainer's keys and lines.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Error">Where failures go, each after the tool's name.</param>
/// <param name="Testbed">The running testbed.</param>
/// <param name="Git">The checkout, to tell what the build has.</param>
/// <param name="GitHub">Tells what became of a finding's issue.</param>
/// <param name="Clock">Every timestamp.</param>
/// <param name="Display">How the run's views are shown.</param>
internal sealed record WizardSeams(
    IKeys Keys, TextWriter Output, TextWriter Error, ITestbed Testbed, IHandsOnGit Git, IHandsOnGitHub GitHub, TimeProvider Clock, Display Display);

/// <summary>
/// The hands-on wizard: walks the maintainer through the checks on one device, against the running testbed, and
/// writes the run's report, its logs and images beside it (<c>tools/hands-on/README.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// What it was started for (<see cref="IWizardRequest"/>) plans the walk (<see cref="IRunPlanner"/>), and <see cref="TestbedPreflight"/>
/// gets the testbed ready first. A resume goes on at the next unanswered check, with the report's progress and answers. An
/// area the run leaves out is not shown, set up or recorded.
/// </para>
/// <para>
/// The run goes in legs (<see cref="Selection.Plan"/>): first each area's checks that need no condition, then a pass per
/// condition over the areas with checks that need it. A pass says how to set its condition, which can be skipped, and at its
/// end how to unset it.
/// </para>
/// <para>
/// Each leg opens with its area's summary and the state to start in; then the wizard runs the area's setup (a failed one is
/// tried again, or the leg skipped after the reset) and shows each step once, after the step's own setup, asking its checks
/// in turn. An area's first leg ends with "Anything else?", which the report then lists as done. The reset of an area whose
/// setup ran runs at the leg's end and on every exit. The report is written after every answer (<see cref="RunAnswers"/>).
/// </para>
/// <para>
/// Each check is a view of its own (<see cref="RunScreen"/>), and what the testbed prints for its step stands under it, the
/// setups' output included. A visit of an earlier answer runs no setup or reset.
/// </para>
/// <para>
/// A run walked to its end prints the report's path, the count of each answer, the blocking checks answered with a finding,
/// and the <c>/hands-on-report</c> command for the report.
/// </para>
/// </remarks>
internal sealed partial class Wizard
{
    private readonly Checklist checklist;
    private readonly HandsOnSettings settings;
    private readonly WizardSeams seams;
    private readonly Prompts prompts;
    private readonly TestbedCommands commands;
    private readonly IRunPlanner planner;
    private readonly List<string> notices = [];
    private Leg? toReset;
    private bool resetFailed;

    private Wizard(Checklist checklist, HandsOnSettings settings, WizardSeams seams, Prompts prompts, IWizardRequest request)
    {
        (this.checklist, this.settings, this.seams, this.prompts) = (checklist, settings, seams, prompts);
        commands = new TestbedCommands(seams.Testbed, prompts, seams.Output);
        var preflight = new TestbedPreflight(prompts, seams.Keys, seams.Testbed, commands, seams.Git);
        planner = request.PlannerWith(new PlanTools(checklist, new ReportFolder(settings.Reports), prompts, preflight, seams));
    }

    private static Choice SkipArea => new('s', "skip area");

    private static Choice SkipPass => new('s', "skip pass");

    /// <summary>Runs the wizard and returns its exit code: 0 done or quit, 1 a reset failed.</summary>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="request">What it was started for.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A step failed, a file could not be read or written, or a named check can't be asked.</exception>
    public static async Task<int> RunAsync(HandsOnSettings settings, WizardSeams seams, IWizardRequest request, CancellationToken ct)
    {
        try
        {
            var checklist = await Checks.ReadAsync(settings.Checks, seams.Testbed, ct);
            var prompts = new Prompts(seams.Keys, seams.Output, Tick(settings.Tick ?? "1"), seams.Display);
            return await new Wizard(checklist, settings, seams, prompts, request).RunAsync(ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new ToolStopException(e.Message);
        }
    }

    private static TimeSpan Tick(string text)
        => Seconds().IsMatch(text) && double.Parse(text, CultureInfo.InvariantCulture) is > 0 and var seconds
            ? TimeSpan.FromSeconds(seconds)
            : throw new ToolStopException($"HANDS_ON_TICK is not a number of seconds above 0: {text}");

    [GeneratedRegex(@"\A[0-9]*\.?[0-9]+\z")]
    private static partial Regex Seconds();

    private async Task<int> RunAsync(CancellationToken ct)
    {
        try
        {
            await WalkAsync(ct);
        }
        catch (QuitException)
        {
            await SayNoticesAsync();
            await prompts.SayAsync(planner.Resumable is null ? "\nStopped.\n" : $"\nStopped. {ResumeHint(planner.Resumable)}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && planner.Resumable is not null)
        {
            await SayNoticesAsync();
            await prompts.SayAsync($"\n{ResumeHint(planner.Resumable)}");
            throw;
        }
        finally
        {
            await ResetAsync(CancellationToken.None);
        }

        return resetFailed ? 1 : 0;
    }

    private string ResumeHint(RunReport report) => $"Run scripts/hands-on.sh{planner.ArgumentsToResume(report)} again to resume {report.Path}.\n";

    private async Task WalkAsync(CancellationToken ct)
    {
        if (await planner.PlanAsync(ct) is { } plan)
            await WalkLegsAsync(plan.Report, plan.Legs, ct);
    }

    private async Task WalkLegsAsync(RunReport report, IReadOnlyList<Leg> legs, CancellationToken ct)
    {
        var answers = new RunAnswers(seams.Testbed, seams.Clock, notices.Add, report, legs);
        var screen = new RunScreen(
            prompts, seams.Display.Ink, answers, notices, commands, new AnswerPrompts(prompts, settings.Home), leg => toReset == leg);
        var walk = new Walk(answers, screen);
        foreach (var leg in legs.Where(leg => leg.Condition is null && !answers.IsOver(leg)))
            await RunLegAsync(walk, leg, ct);
        foreach (var condition in checklist.Conditions)
            await RunPassAsync(walk, condition, [.. legs.Where(leg => leg.Condition == condition && !answers.IsOver(leg))], ct);
        report.Finish(RunReport.Now(seams.Clock));
        await SayNoticesAsync();
        await prompts.SayAsync(Ending(report));
    }

    private static string Ending(RunReport report)
    {
        var blocking = report.Results.Where(result => result.IsBlockingFinding).Select(result => result.Id).ToList();
        return $"\nReport: {report.Path}\n"
            + $"Answers: {report.Counts}\n"
            + $"Blocking findings: {(blocking.Count > 0 ? string.Join(", ", blocking) : "none")}\n"
            + $"Turn it into issues with:\n/hands-on-report {report.Path}\n";
    }

    private async Task RunPassAsync(Walk walk, Condition condition, IReadOnlyList<Leg> legs, CancellationToken ct)
    {
        if (legs.Count == 0)
            return;
        if (await walk.Screen.ChooseAsync(views => views.Pass(condition), [Choice.Enter("start"), SkipPass], ct) == SkipPass)
        {
            foreach (var leg in legs)
                await walk.Answers.SkipRestAsync(leg, Answer.PassSkipped, ct);
            return;
        }

        foreach (var leg in legs)
            await RunLegAsync(walk, leg, ct);
        notices.Add(condition.Unset);
    }

    private async Task RunLegAsync(Walk walk, Leg leg, CancellationToken ct)
    {
        var walked = (walk.Answers.IsAnswered(leg)
                || await walk.Screen.ChooseAsync(views => views.Opening(leg), [Choice.Enter("start"), SkipArea], ct) != SkipArea)
            && await AskLegAsync(walk, leg, ct);
        if (walked && leg.IsOwnStart)
            walk.Answers.Report.EndArea(leg.Area.Id);
        await ResetAsync(ct);
        if (!walked)
            await walk.Answers.SkipRestAsync(leg, Answer.AreaSkipped, ct);
    }

    /// <summary>Asks the leg's checks, then an area's first leg's "Anything else?"; <c>false</c> when a setup was given up.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> AskLegAsync(Walk walk, Leg leg, CancellationToken ct)
    {
        var printed = new StringBuilder();
        while (!walk.Answers.IsAnswered(leg))
        {
            if (toReset is null && !await SetUpAsync(leg, printed, ct))
                return false;
            var entry = walk.Answers.EntriesOf(leg)[walk.Answers.NextIn(leg)];
            if (!await OpenStepAsync(walk, leg, leg.StepOf(entry.Check), printed, ct))
                return false;
            await walk.Screen.AskCheckAsync(entry, ct);
        }

        if (leg.IsOwnStart)
            await walk.Screen.AskAnythingElseAsync(leg, ct);
        return true;
    }

    private Task<bool> SetUpAsync(Leg leg, StringBuilder printed, CancellationToken ct)
    {
        toReset = leg;
        return RunSetupAsync(leg.Area.Setup, printed, ct);
    }

    private async Task<bool> RunSetupAsync(IReadOnlyList<IReadOnlyList<string>> setup, StringBuilder printed, CancellationToken ct)
    {
        foreach (var command in setup)
        {
            while (!await commands.RunAsync(command, printed, ct))
            {
                await prompts.SayAsync($"  the setup {Quoted(command)} failed\n");
                if (await prompts.ChooseAsync([new Choice('r', "try again"), SkipArea, Choice.Stop], ct) == SkipArea)
                    return false;
            }
        }

        return true;
    }

    /// <summary>Runs a step's setup, unless it is the one the run stands at; <c>false</c> when it was given up.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="step">The step.</param>
    /// <param name="printed">What the testbed printed since the step before; the step takes it.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> OpenStepAsync(Walk walk, Leg leg, Step step, StringBuilder printed, CancellationToken ct)
    {
        if (walk.Screen.IsAt(leg, step))
            return true;
        if (!await RunSetupAsync(step.Setup, printed, ct))
            return false;
        await walk.Screen.GoToAsync(leg, step, printed.ToString(), ct);
        printed.Clear();
        return true;
    }

    private async Task ResetAsync(CancellationToken ct)
    {
        foreach (var command in toReset?.Area.Reset ?? [])
        {
            if (!await commands.RunAsync(command, ct))
            {
                var failure = $"the reset {Quoted(command)} failed";
                await seams.Error.WriteLineAsync(failure.AsMemory(), CancellationToken.None);
                notices.Add(failure);
                resetFailed = true;
            }
        }

        toReset = null;
    }

    private static string Quoted(IReadOnlyList<string> command) => JsonSerializer.Serialize(command);

    private Task SayNoticesAsync() => prompts.SayAsync(string.Concat(notices.Select(notice => $"\n{notice}\n")));

    /// <summary>A run being walked.</summary>
    /// <param name="Answers">Its answers.</param>
    /// <param name="Screen">Where it shows and asks.</param>
    private sealed record Walk(RunAnswers Answers, RunScreen Screen);
}
