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
/// <param name="Git">The checkout, to tell how far the build is behind master.</param>
/// <param name="Clock">Every timestamp.</param>
internal sealed record WizardSeams(
    IKeys Keys, TextWriter Output, TextWriter Error, ITestbed Testbed, IHandsOnGit Git, TimeProvider Clock);

/// <summary>
/// The hands-on wizard: walks the maintainer through the checks on one device, against the running testbed, and
/// writes the run's report, its logs and images beside it (<c>tools/hands-on/README.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// A run asks for the device, then resumes one of its unfinished reports (<see cref="UnfinishedRuns"/>) or starts a new
/// one. A resume goes on at the next unanswered check, with the report's scope, its areas, its progress and the leg's
/// answers to undo. A new run asks for the scope (<see cref="Scope"/>), the areas and the OS and browser versions; one
/// started for named checks offers only the devices they all run on, and asks for neither scope nor areas. Either way,
/// <see cref="TestbedPreflight"/> gets the testbed ready first. An area the run leaves out is not shown, set up or
/// recorded.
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
/// setup ran runs at the leg's end and on every exit. The report is written after every answer (<see cref="LegAnswers"/>)
/// and undo.
/// </para>
/// <para>
/// A run walked to its end prints the report's path, the count of each answer, the blocking checks answered with an issue,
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
    private readonly TestbedPreflight preflight;
    private readonly ReportFolder reports;
    private readonly IReadOnlyList<string>? named;
    private RunReport? resumable;
    private Area? toReset;
    private bool resetFailed;

    private Wizard(Checklist checklist, HandsOnSettings settings, WizardSeams seams, Prompts prompts, IReadOnlyList<string>? named)
    {
        (this.checklist, this.settings, this.seams, this.prompts, this.named) = (checklist, settings, seams, prompts, named);
        commands = new TestbedCommands(seams.Testbed, prompts, seams.Output);
        preflight = new TestbedPreflight(prompts, seams.Testbed, commands, seams.Git);
        reports = new ReportFolder(settings.Reports);
    }

    private static Choice Issue => new('i', AnswerKinds.Issue);

    private static Choice Note => new('n', AnswerKinds.Note);

    private static Choice Skip => new('s', AnswerKinds.Skip);

    private static Choice Undo => new('u', "undo");

    private static Choice Done => Choice.Enter("done");

    private static Choice Run => new('r', "run");

    private static Choice RunAgain => new('r', "run again");

    private static Choice SkipArea => new('s', "skip area");

    private static Choice SkipPass => new('s', "skip pass");

    /// <summary>Runs the wizard and returns its exit code: 0 done or quit, 1 a reset failed.</summary>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="named">The ids of the only checks to ask, in a new run; <c>null</c> to ask what to run.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A step failed, a file could not be read or written, or a named check can't be asked.</exception>
    public static async Task<int> RunAsync(HandsOnSettings settings, WizardSeams seams, IReadOnlyList<string>? named, CancellationToken ct)
    {
        try
        {
            var checklist = await Checks.ReadAsync(settings.Checks, seams.Testbed, ct);
            var prompts = new Prompts(seams.Keys, seams.Output, Tick(settings.Tick ?? "1"));
            return await new Wizard(checklist, settings, seams, prompts, named).RunAsync(ct);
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
            await prompts.SayAsync(resumable is null ? "\nStopped.\n" : $"\nStopped. {ResumeHint(resumable)}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && resumable is not null)
        {
            await prompts.SayAsync($"\n{ResumeHint(resumable)}");
            throw;
        }
        finally
        {
            await ResetAsync(CancellationToken.None);
        }

        return resetFailed ? 1 : 0;
    }

    private static string ResumeHint(RunReport report) => $"Run scripts/hands-on.sh again to resume {report.Path}.\n";

    private async Task WalkAsync(CancellationToken ct)
    {
        var device = await prompts.PickAsync("Device?", named is null ? checklist.Devices : DevicesOf(named), device => device.Name, ct);
        var unfinished = named is not null ? null : await new UnfinishedRuns(prompts, reports, checklist.Areas, seams.Clock).PickAsync(device.Id, ct);
        var history = new History(reports.Of(device.Id));
        var (report, selection) = unfinished is null
            ? await StartAsync(device, history, ct)
            : (unfinished, await ResumeAsync(unfinished, device, history, ct));
        var legs = selection.Plan(checklist).Select(leg => new LegAnswers(seams.Testbed, seams.Clock, prompts, report, leg)).ToList();
        foreach (var answers in legs.Where(answers => answers.Leg.IsOwnStart && !answers.IsOver))
            await RunLegAsync(report, answers, ct);
        foreach (var condition in checklist.Conditions)
            await RunPassAsync(report, condition, [.. legs.Where(answers => answers.Leg.Condition == condition && !answers.IsOver)], ct);
        report.Finish(RunReport.Now(seams.Clock));
        await prompts.SayAsync(Ending(report));
    }

    private List<Device> DevicesOf(IReadOnlyList<string> checkIds)
    {
        var checks = checkIds.Select(id => checklist.Areas.SelectMany(area => area.Checks).FirstOrDefault(check => check.Id == id)
            ?? throw new ToolStopException($"there is no check {id}")).ToList();
        if (checks.Find(check => check.NotCovered) is { } never)
            throw new ToolStopException($"{never.Id} is never asked: its notCovered says why");
        var devices = checklist.Devices.Where(device => checks.TrueForAll(check => check.Devices.Contains(device.Id))).ToList();
        return devices.Count > 0 ? devices : throw new ToolStopException($"no device runs all of {string.Join(", ", checkIds)}");
    }

    private async Task<(RunReport Report, Selection Selection)> StartAsync(Device device, History history, CancellationToken ct)
    {
        var build = await preflight.NewRunAsync(ct);
        var selection = named is null
            ? await PickSelectionAsync(device, history, ct)
            : new Selection(device.Id, Scope.Every, null, history) { CheckIds = named };
        var os = await prompts.AskAsync("OS and version?", ct);
        var browser = await prompts.AskAsync("Browser and version (or the app)?", ct);
        resumable = reports.Start(new RunDetails(device, selection.Scope.Name, selection.AreaIds, named, os, browser, build), RunReport.Now(seams.Clock));
        return (resumable, selection);
    }

    private async Task<Selection> PickSelectionAsync(Device device, History history, CancellationToken ct)
    {
        var scope = await prompts.PickAsync("Scope?", Scope.All, scope => scope.Label, ct);
        var everyArea = new Selection(device.Id, scope, null, history);
        return everyArea with { AreaIds = await PickAreasAsync(everyArea, ct) };
    }

    private async Task<IReadOnlyList<string>?> PickAreasAsync(Selection everyArea, CancellationToken ct)
    {
        var options = checklist.Areas.Where(area => everyArea.ChecksOf(area).Count > 0).ToList();
        if (options.Count == 0)
            return null;
        var picked = await prompts.PickAnyAsync("Areas (numbers, Enter for all)?", options, area => area.Name, ct);
        return picked.Count == 0 ? null : [.. picked.Select(area => area.Id)];
    }

    private async Task<Selection> ResumeAsync(RunReport report, Device device, History history, CancellationToken ct)
    {
        var scope = Scope.Named(report.Scope) ?? throw new ToolStopException($"{report.Path} has an unknown scope: {report.Scope}");
        var areas = report.Areas?.Intersect(checklist.Areas.Select(area => area.Id)).ToList();
        if (areas is { Count: 0 })
            throw new ToolStopException($"{report.Path} has no area the checklist still has");
        resumable = report;
        await prompts.SayAsync($"Resuming {report.Path} ({scope.Name}{(areas is null ? "" : $"; {string.Join(", ", areas)}")}).\n");
        await preflight.ResumeAsync(report.Build, ct);
        return new Selection(device.Id, scope, areas, history) { CheckIds = report.Checks };
    }

    private static string Ending(RunReport report)
    {
        var blocking = report.Results.Where(result => result.IsBlockingIssue).Select(result => result.Id).ToList();
        return $"\nReport: {report.Path}\n"
            + $"Answers: {report.Counts}\n"
            + $"Blocking issues: {(blocking.Count > 0 ? string.Join(", ", blocking) : "none")}\n"
            + $"Turn it into issues with:\n/hands-on-report {report.Path}\n";
    }

    private async Task RunPassAsync(RunReport report, Condition condition, IReadOnlyList<LegAnswers> legs, CancellationToken ct)
    {
        if (legs.Count == 0)
            return;
        await prompts.SayAsync($"\n== {condition.Name} ==\n{condition.Set}\n");
        if (await prompts.ChooseAsync([Choice.Enter("start"), SkipPass, Choice.Stop], ct) == SkipPass)
        {
            foreach (var answers in legs)
                await answers.SkipRestAsync(Answer.PassSkipped, ct);
            return;
        }

        foreach (var answers in legs)
            await RunLegAsync(report, answers, ct);
        await prompts.SayAsync($"\n{condition.Unset}\n");
    }

    private async Task RunLegAsync(RunReport report, LegAnswers answers, CancellationToken ct)
    {
        var walked = await OpenAsync(answers, ct) && await AskLegAsync(answers, ct);
        if (walked && answers.Leg.IsOwnStart)
            report.EndArea(answers.Leg.Area.Id);
        await ResetAsync(ct);
        if (!walked)
            await answers.SkipRestAsync(Answer.AreaSkipped, ct);
    }

    private async Task<bool> OpenAsync(LegAnswers answers, CancellationToken ct)
    {
        var area = answers.Leg.Area;
        if (answers.IsAnswered)
        {
            await prompts.SayAsync($"\n== {area.Name} ==\nTap around: {area.TapAround}\n");
            return true;
        }

        await prompts.SayAsync($"\n== {answers.Leg.Heading} ==\n{area.Summary}\nStart in: {area.StartIn}\n");
        return await prompts.ChooseAsync([Choice.Enter("start"), SkipArea, Choice.Stop], ct) != SkipArea;
    }

    /// <summary>Asks the leg's checks, then an area's first leg's "Anything else?"; <c>false</c> when a setup was given up.</summary>
    /// <param name="answers">The leg.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> AskLegAsync(LegAnswers answers, CancellationToken ct)
    {
        var leg = answers.Leg;
        var position = answers.NextFrom(0);
        ShownStep? shown = null;
        while (true)
        {
            Outcome outcome;
            if (position < leg.Checks.Count)
            {
                if (toReset is null && !await SetUpAsync(leg.Area, ct))
                    return false;
                shown = await ShowStepAsync(leg, leg.StepAt(position), shown, ct);
                if (shown is null)
                    return false;
                outcome = await AskCheckAsync(answers, position, shown, ct);
                if (outcome == Outcome.Answered)
                {
                    position = answers.NextFrom(position + 1);
                    if (position == leg.Checks.Count && leg.IsOwnStart)
                        await prompts.SayAsync($"\nTap around: {leg.Area.TapAround}\n");
                }
            }
            else if (leg.IsOwnStart)
            {
                shown = null;
                outcome = await AskAnythingElseAsync(answers, ct);
            }
            else
            {
                outcome = Outcome.Done;
            }

            if (outcome == Outcome.Done)
                return true;
            if (outcome == Outcome.Undo)
            {
                await answers.UndoAsync();
                position = answers.NextFrom(0);
            }
        }
    }

    private Task<bool> SetUpAsync(Area area, CancellationToken ct)
    {
        toReset = area;
        return RunSetupAsync(area.Setup, ct);
    }

    private async Task<bool> RunSetupAsync(IReadOnlyList<IReadOnlyList<string>> setup, CancellationToken ct)
    {
        foreach (var command in setup)
        {
            while (!await commands.RunAsync(command, ct))
            {
                await prompts.SayAsync($"  the setup {Quoted(command)} failed\n");
                if (await prompts.ChooseAsync([new Choice('r', "try again"), SkipArea, Choice.Stop], ct) == SkipArea)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Shows a step after its setup, unless it is the one on the screen; <c>null</c> when its setup was given up.
    /// </summary>
    /// <param name="leg">The leg.</param>
    /// <param name="step">The step.</param>
    /// <param name="shown">The step on the screen.</param>
    /// <param name="ct">A signal.</param>
    private async Task<ShownStep?> ShowStepAsync(Leg leg, Step step, ShownStep? shown, CancellationToken ct)
    {
        if (ReferenceEquals(shown?.Step, step))
            return shown;
        if (!await RunSetupAsync(step.Setup, ct))
            return null;
        await prompts.SayAsync($"\nDo: {step.Do}\n");
        var cases = leg.CasesOf(step);
        if (cases.Count > 0)
            await seams.Testbed.RunAsync(["links", .. cases], seams.Output, ct);
        if (step.Command is { } command)
            await prompts.SayAsync($"r runs: scripts/testbed.sh {string.Join(' ', command)}\n");
        return new ShownStep(step) { HasRun = step.Command is null };
    }

    private async Task ResetAsync(CancellationToken ct)
    {
        var reset = toReset?.Reset ?? [];
        toReset = null;
        foreach (var command in reset)
        {
            if (!await commands.RunAsync(command, ct))
            {
                await seams.Error.WriteLineAsync($"the reset {Quoted(command)} failed".AsMemory(), CancellationToken.None);
                resetFailed = true;
            }
        }
    }

    private static string Quoted(IReadOnlyList<string> command) => JsonSerializer.Serialize(command);

    private async Task<Outcome> AskCheckAsync(LegAnswers answers, int position, ShownStep shown, CancellationToken ct)
    {
        var question = answers.QuestionAt(position, shown.Commands);
        var check = question.Check;
        await prompts.SayAsync($"\n[{answers.Leg.PlaceOf(position)}] {check.Id}{(check.Blocking ? "  (blocking)" : "")}\nSee: {check.See}\n");
        if (check.Refs.Count > 0)
            await prompts.SayAsync($"refs: {string.Join(' ', check.Refs)}\n");
        var undo = UndoOf(answers);
        Outcome? outcome = null;
        while (outcome is null)
        {
            var choice = shown.HasRun ? await ChooseAnswerAsync(shown, undo, ct) : await FirstRunAsync(shown, undo, ct);
            if (choice == Run)
                shown.HasRun = true;
            else
                outcome = await AnswerAsync(choice, question, answers, ct);
        }

        return outcome.Value;
    }

    private async Task<Choice> FirstRunAsync(ShownStep shown, IReadOnlyList<Choice> undo, CancellationToken ct)
    {
        while (true)
        {
            var choice = await prompts.ChooseAsync([Run, Skip, .. undo, Choice.Stop], ct);
            if (choice != Run || await commands.RunAsync(shown.Step.Command!, shown.Commands, ct))
                return choice;
            await prompts.SayAsync("  the command failed; r to try again\n");
        }
    }

    private async Task<Choice> ChooseAnswerAsync(ShownStep shown, IReadOnlyList<Choice> undo, CancellationToken ct)
    {
        var (command, wait) = (shown.Step.Command, shown.Step.Wait);
        IReadOnlyList<Choice> again = command is null ? [] : [RunAgain];
        IReadOnlyList<Choice> timer = wait > 0 ? [Choice.Timer(wait)] : [];
        while (true)
        {
            var choice = await prompts.ChooseAsync([Choice.Enter(AnswerKinds.Ok), Issue, Skip, Note, .. again, .. timer, .. undo, Choice.Stop], ct);
            if (choice != RunAgain)
                return choice;
            if (!await commands.RunAsync(command!, shown.Commands, ct))
                await prompts.SayAsync("  the command failed\n");
        }
    }

    private async Task<Outcome> AskAnythingElseAsync(LegAnswers answers, CancellationToken ct)
    {
        var question = answers.AnythingElse();
        Outcome? outcome = null;
        while (outcome is null)
        {
            var choice = await prompts.ChooseAsync($"{question.Check.See} ", [Issue, Note, .. UndoOf(answers), Done, Choice.Stop], ct);
            outcome = choice == Done ? Outcome.Done : await AnswerAsync(choice, question, answers, ct);
        }

        return outcome.Value;
    }

    private static IReadOnlyList<Choice> UndoOf(LegAnswers answers) => answers.CanUndo ? [Undo] : [];

    /// <summary>Records the answer <paramref name="choice"/> makes; <c>null</c> when Esc went back to the choice.</summary>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="answers">Where it is recorded.</param>
    /// <param name="ct">A signal.</param>
    private async Task<Outcome?> AnswerAsync(Choice choice, Question question, LegAnswers answers, CancellationToken ct)
    {
        if (choice == Undo)
            return Outcome.Undo;
        var draft = question.Draft;
        IReadOnlyList<string> images = [];
        IReadOnlyList<Func<Task<bool>>> steps = choice switch
        {
            _ when choice == Issue => [SeenAsync, ExpectedAsync, ImagesAsync],
            _ when choice == Note => [NoteAsync, ImagesAsync],
            _ when choice == Skip => [ReasonAsync],
            _ => [],
        };
        if (!await StepThroughAsync(steps))
            return null;
        await answers.RecordAsync(question, AnswerOf(choice, draft), images, ct);
        return Outcome.Answered;

        async Task<bool> SeenAsync() => await EditedAsync("What did you see?", draft.Seen, text => draft.Seen = text, ct);
        async Task<bool> ExpectedAsync() => await EditedAsync("What did you expect?", draft.Expected, text => draft.Expected = text, ct);
        async Task<bool> NoteAsync() => await EditedAsync("Note:", draft.Seen, text => draft.Seen = text, ct);
        async Task<bool> ReasonAsync() => await EditedAsync("Why (optional)?", draft.Reason, text => draft.Reason = text, ct);

        async Task<bool> ImagesAsync()
        {
            (images, var left) = await prompts.FilesAsync(
                "Images (drag them in, Enter when done; they move beside the report)?", draft.Images, settings.Home, ct);
            if (left is null)
                return true;
            draft.Images = left;
            return false;
        }
    }

    /// <summary>Takes the steps in turn, and the one before again when a step is left; <c>false</c> when the first is.</summary>
    /// <param name="steps">The steps, each <c>false</c> when Esc left it.</param>
    private async Task<bool> StepThroughAsync(IReadOnlyList<Func<Task<bool>>> steps)
    {
        if (steps.Count > 0)
            await prompts.SayAsync("  Esc goes back; what you typed stays\n");
        var step = 0;
        while (step >= 0 && step < steps.Count)
            step += await steps[step]() ? 1 : -1;
        return step >= 0;
    }

    private async Task<bool> EditedAsync(string prompt, string text, Action<string> keep, CancellationToken ct)
    {
        var line = await prompts.EditAsync(prompt, text, ct);
        keep(line.Text);
        return !line.WentBack;
    }

    private static Answer AnswerOf(Choice choice, Draft draft)
    {
        if (choice == Issue)
            return new Answer(AnswerKinds.Issue) { Seen = draft.Seen, Expected = draft.Expected };
        if (choice == Note)
            return new Answer(AnswerKinds.Note) { Note = draft.Seen };
        if (choice == Skip)
            return new Answer(AnswerKinds.Skip) { Reason = draft.Reason.Length == 0 ? null : draft.Reason };
        return new Answer(AnswerKinds.Ok);
    }

    /// <summary>The step on the screen.</summary>
    /// <param name="Step">The step.</param>
    private sealed record ShownStep(Step Step)
    {
        /// <summary>Its command ran, or it has none.</summary>
        public bool HasRun { get; set; }

        /// <summary>Its command's runs, and their output.</summary>
        public StringBuilder Commands { get; } = new();
    }

    private enum Outcome
    {
        Answered = 0,
        Undo = 1,
        Done = 2,
    }
}
