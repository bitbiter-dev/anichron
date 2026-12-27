using Anichron.Tools.Terminal;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>Where the wizard reads and writes, and its timer's tick.</summary>
/// <param name="Checks">The checks file.</param>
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
/// The hands-on wizard: walks the maintainer through the checks file on one device, against the running testbed, and
/// writes the run's report, its logs and images beside it (<c>tools/hands-on/README.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// A run asks for the device, then resumes one of its unfinished reports (<see cref="UnfinishedRuns"/>) or starts a new
/// one. A resume goes on at the next unanswered check, with the report's scope, its areas, its progress and the area's
/// answers to undo. A new run asks for the scope (<see cref="Scope"/>), the areas and the OS and browser versions. Either
/// way, <see cref="TestbedPreflight"/> gets the testbed ready first. An area the run leaves out is not shown, set up or
/// recorded.
/// </para>
/// <para>
/// Each area opens with its summary and the state to start in; then the wizard runs its setup (a failed one is tried
/// again, or the area skipped after its reset), asks each check and ends with "Anything else?", which the report then
/// lists as done. The reset of an area whose setup ran runs at its end and on every exit. The report is written after
/// every answer (<see cref="AreaAnswers"/>) and undo.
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
    private RunReport? resumable;
    private Area? toReset;
    private bool resetFailed;

    private Wizard(Checklist checklist, HandsOnSettings settings, WizardSeams seams, Prompts prompts)
    {
        (this.checklist, this.settings, this.seams, this.prompts) = (checklist, settings, seams, prompts);
        commands = new TestbedCommands(seams.Testbed, prompts, seams.Output);
        preflight = new TestbedPreflight(prompts, seams.Keys, seams.Testbed, commands, seams.Git);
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

    /// <summary>Runs the wizard and returns its exit code: 0 done or quit, 1 a reset failed.</summary>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A step failed, or a file could not be read or written.</exception>
    public static async Task<int> RunAsync(HandsOnSettings settings, WizardSeams seams, CancellationToken ct)
    {
        try
        {
            var checklist = await Checks.ReadAsync(settings.Checks, seams.Testbed, ct);
            var prompts = new Prompts(seams.Keys, seams.Output, Tick(settings.Tick ?? "1"));
            return await new Wizard(checklist, settings, seams, prompts).RunAsync(ct);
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
        var device = await prompts.PickAsync("Device?", checklist.Devices, device => device.Name, ct);
        var unfinished = await new UnfinishedRuns(prompts, reports, checklist.Areas, seams.Clock).PickAsync(device.Id, ct);
        var history = new History(reports.Of(device.Id));
        var (report, selection) = unfinished is null
            ? await StartAsync(device, history, ct)
            : (unfinished, await ResumeAsync(unfinished, device, history, ct));
        foreach (var plan in selection.Plan(checklist.Areas))
            await RunAreaAsync(report, plan, ct);
        report.Finish(RunReport.Now(seams.Clock));
        await prompts.SayAsync(Ending(report));
    }

    private async Task<(RunReport Report, Selection Selection)> StartAsync(Device device, History history, CancellationToken ct)
    {
        var build = await preflight.NewRunAsync(ct);
        var scope = await prompts.PickAsync("Scope?", Scope.All, scope => scope.Label, ct);
        var everyArea = new Selection(device.Id, scope, null, history);
        var selection = everyArea with { AreaIds = await PickAreasAsync(everyArea, ct) };
        var os = await prompts.AskAsync("OS and version?", ct);
        var browser = await prompts.AskAsync("Browser and version (or the app)?", ct);
        resumable = reports.Start(new RunDetails(device, scope.Name, selection.AreaIds, os, browser, build), RunReport.Now(seams.Clock));
        return (resumable, selection);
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
        var areas = report.Areas?.ToList();
        if (areas?.Except(checklist.Areas.Select(area => area.Id)).FirstOrDefault() is { } unknown)
            throw new ToolStopException($"{report.Path} has an unknown area: {unknown}");
        resumable = report;
        await prompts.SayAsync($"Resuming {report.Path} ({scope.Name}{(areas is null ? "" : $"; {string.Join(", ", areas)}")}).\n");
        await preflight.ResumeAsync(report.Build, ct);
        return new Selection(device.Id, scope, areas, history);
    }

    private static string Ending(RunReport report)
    {
        var blocking = report.Results.Where(result => result.IsBlockingIssue).Select(result => result.Id).ToList();
        return $"\nReport: {report.Path}\n"
            + $"Answers: {report.Counts}\n"
            + $"Blocking issues: {(blocking.Count > 0 ? string.Join(", ", blocking) : "none")}\n"
            + $"Turn it into issues with:\n/hands-on-report {report.Path}\n";
    }

    private async Task RunAreaAsync(RunReport report, AreaPlan plan, CancellationToken ct)
    {
        var area = plan.Area;
        var answers = new AreaAnswers(seams.Testbed, seams.Clock, prompts, report, plan);
        var position = answers.NextFrom(0);
        var isAnswered = position == plan.Checks.Count;
        if (isAnswered && (report.IsAreaDone(area.Id) || report.Results.All(result => result.Area != area.Id)))
            return;

        var walked = await OpenAsync(plan, isAnswered, ct) && await AskAreaAsync(answers, position, ct);
        if (walked)
            report.EndArea(area.Id);
        await ResetAsync(ct);
        if (!walked)
            await answers.SkipRestAsync(ct);
    }

    private async Task<bool> OpenAsync(AreaPlan plan, bool isAnswered, CancellationToken ct)
    {
        var area = plan.Area;
        if (isAnswered)
        {
            await prompts.SayAsync($"\n== {area.Name} ==\nTap around: {area.TapAround}\n");
            return true;
        }

        await prompts.SayAsync($"\n== {plan.Heading} ==\n{area.Summary}\nStart in: {area.StartIn}\n");
        return await prompts.ChooseAsync([Choice.Enter("start"), SkipArea, Choice.Stop], ct) != SkipArea;
    }

    private async Task<bool> AskAreaAsync(AreaAnswers answers, int position, CancellationToken ct)
    {
        var plan = answers.Plan;
        while (true)
        {
            var atCheck = position < plan.Checks.Count;
            if (atCheck && toReset is null && !await SetUpAsync(plan.Area, ct))
                return false;
            var outcome = atCheck ? await AskCheckAsync(answers, position, ct) : await AskAnythingElseAsync(answers, ct);
            if (outcome == Outcome.Done)
                return true;
            if (outcome == Outcome.Undo)
            {
                await answers.UndoAsync();
                position = answers.NextFrom(0);
            }
            else if (atCheck)
            {
                position = answers.NextFrom(position + 1);
                if (position == plan.Checks.Count)
                    await prompts.SayAsync($"\nTap around: {plan.Area.TapAround}\n");
            }
        }
    }

    private async Task<bool> SetUpAsync(Area area, CancellationToken ct)
    {
        toReset = area;
        foreach (var command in area.Setup)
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

    private async Task<Outcome> AskCheckAsync(AreaAnswers answers, int position, CancellationToken ct)
    {
        var question = answers.QuestionAt(position);
        var check = question.Check;
        await prompts.SayAsync($"\n[{answers.Plan.PlaceOf(position)}] {check.Id}{(check.Blocking ? "  (blocking)" : "")}\n{check.Text}\n");
        if (check.Cases.Count > 0)
            await seams.Testbed.RunAsync(["links", .. check.Cases], seams.Output, ct);
        if (check.Refs.Count > 0)
            await prompts.SayAsync($"refs: {string.Join(' ', check.Refs)}\n");
        if (check.Command is { } command)
            await prompts.SayAsync($"r runs: scripts/testbed.sh {string.Join(' ', command)}\n");
        var undo = UndoOf(answers);
        var hasRun = check.Command is null;
        Outcome? outcome = null;
        while (outcome is null)
        {
            var choice = hasRun ? await ChooseAnswerAsync(question, undo, ct) : await FirstRunAsync(check.Command!, question, undo, ct);
            if (choice == Run)
                hasRun = true;
            else
                outcome = await AnswerAsync(choice, question, answers, ct);
        }

        return outcome.Value;
    }

    private async Task<Choice> FirstRunAsync(IReadOnlyList<string> command, Question question, IReadOnlyList<Choice> undo, CancellationToken ct)
    {
        while (true)
        {
            var choice = await prompts.ChooseAsync([Run, Skip, .. undo, Choice.Stop], ct);
            if (choice != Run || await commands.RunAsync(command, question.Commands, ct))
                return choice;
            await prompts.SayAsync("  the command failed; r to try again\n");
        }
    }

    private async Task<Choice> ChooseAnswerAsync(Question question, IReadOnlyList<Choice> undo, CancellationToken ct)
    {
        var (command, wait) = (question.Check.Command, question.Check.Wait);
        IReadOnlyList<Choice> again = command is null ? [] : [RunAgain];
        IReadOnlyList<Choice> timer = wait > 0 ? [Choice.Timer(wait)] : [];
        while (true)
        {
            var choice = await prompts.ChooseAsync([Choice.Enter(AnswerKinds.Ok), Issue, Skip, Note, .. again, .. timer, .. undo, Choice.Stop], ct);
            if (choice != RunAgain)
                return choice;
            if (!await commands.RunAsync(command!, question.Commands, ct))
                await prompts.SayAsync("  the command failed\n");
        }
    }

    private async Task<Outcome> AskAnythingElseAsync(AreaAnswers answers, CancellationToken ct)
    {
        var question = answers.AnythingElse();
        Outcome? outcome = null;
        while (outcome is null)
        {
            var choice = await prompts.ChooseAsync($"{question.Check.Text} ", [Issue, Note, .. UndoOf(answers), Done, Choice.Stop], ct);
            outcome = choice == Done ? Outcome.Done : await AnswerAsync(choice, question, answers, ct);
        }

        return outcome.Value;
    }

    private static IReadOnlyList<Choice> UndoOf(AreaAnswers answers) => answers.CanUndo ? [Undo] : [];

    /// <summary>Records the answer <paramref name="choice"/> makes; <c>null</c> when Esc went back to the choice.</summary>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="answers">Where it is recorded.</param>
    /// <param name="ct">A signal.</param>
    private async Task<Outcome?> AnswerAsync(Choice choice, Question question, AreaAnswers answers, CancellationToken ct)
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

    private enum Outcome
    {
        Answered = 0,
        Undo = 1,
        Done = 2,
    }
}
