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

/// <summary>What the wizard was started for: a run it asks the maintainer about, unless it names checks or findings.</summary>
internal sealed record WizardRequest
{
    /// <summary>The ids of the only checks to ask, in a new run.</summary>
    public IReadOnlyList<string>? Named { get; init; }

    /// <summary>The findings to ask again, in place of a run.</summary>
    public VerifyRequest? Verify { get; init; }
}

/// <summary>
/// The hands-on wizard: walks the maintainer through the checks on one device, against the running testbed, and
/// writes the run's report, its logs and images beside it (<c>tools/hands-on/README.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// A run asks for the device, then resumes one of its unfinished reports (<see cref="UnfinishedRuns"/>) or starts a new
/// one. A resume goes on at the next unanswered check, with the report's scope, its areas, its progress and its answers.
/// A new run asks for the scope (<see cref="Scope"/>), the areas, and the OS and browser versions, offering the device's
/// last; one started for named checks offers only the devices they all run on, and asks for neither scope nor areas. Either
/// way, <see cref="TestbedPreflight"/> gets the testbed ready first. An area the run leaves out is not shown, set up or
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
/// setup ran runs at the leg's end and on every exit. The report is written after every answer (<see cref="RunAnswers"/>).
/// </para>
/// <para>
/// Each check is a view of its own (<see cref="Views"/>), and what the testbed prints for its step stands under it. From any
/// view of the run, the last answer or one picked in the overview can be visited and changed; a visit runs no setup or
/// reset, and leaving it goes back to where the run stands, the first check without an answer.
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
    private readonly TestbedPreflight preflight;
    private readonly ReportFolder reports;
    private readonly List<string> notices = [];
    private readonly WizardRequest request;
    private RunReport? resumable;
    private Leg? toReset;
    private bool resetFailed;

    private Wizard(Checklist checklist, HandsOnSettings settings, WizardSeams seams, Prompts prompts, WizardRequest request)
    {
        (this.checklist, this.settings, this.seams, this.prompts, this.request) = (checklist, settings, seams, prompts, request);
        commands = new TestbedCommands(seams.Testbed, prompts, seams.Output);
        preflight = new TestbedPreflight(prompts, seams.Keys, seams.Testbed, commands, seams.Git);
        reports = new ReportFolder(settings.Reports);
    }

    private static Choice Finding => new('f', AnswerKinds.Finding);

    private static Choice StillThere => new('f', AnswerKinds.Verifying(AnswerKinds.Finding));

    private static Choice SameAs => new('=', "same as");

    private static Choice Skip => new('s', AnswerKinds.Skip);

    private static Choice Last => new('b', "last answer");

    private static Choice Overview => new('a', "areas");

    private static Choice Details => new('d', "details");

    private static Choice Return => new('c', "continue the run") { TakesEscape = true };

    private static Choice Remove => new('x', "remove");

    private static Choice Done => Choice.Enter("done");

    private static Choice Run => new('r', "run");

    private static Choice RunAgain => new('r', "run again");

    private static Choice SkipArea => new('s', "skip area");

    private static Choice SkipPass => new('s', "skip pass");

    /// <summary>Runs the wizard and returns its exit code: 0 done or quit, 1 a reset failed.</summary>
    /// <param name="settings">Where it reads and writes.</param>
    /// <param name="seams">What it talks to.</param>
    /// <param name="request">What it was started for.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A step failed, a file could not be read or written, or a named check can't be asked.</exception>
    public static async Task<int> RunAsync(HandsOnSettings settings, WizardSeams seams, WizardRequest request, CancellationToken ct)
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
            await prompts.SayAsync(resumable is null ? "\nStopped.\n" : $"\nStopped. {ResumeHint(resumable)}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && resumable is not null)
        {
            await SayNoticesAsync();
            await prompts.SayAsync($"\n{ResumeHint(resumable)}");
            throw;
        }
        finally
        {
            await ResetAsync(CancellationToken.None);
        }

        return resetFailed ? 1 : 0;
    }

    private string ResumeHint(RunReport report) => $"Run scripts/hands-on.sh{VerifyArguments(report)} again to resume {report.Path}.\n";

    private string VerifyArguments(RunReport report)
    {
        if (report.Verifies is not { } verified)
            return "";
        var all = request.Verify!.All ? " --all" : "";
        return $" verify {Path.Combine(report.Folder, verified)}{all}";
    }

    private async Task WalkAsync(CancellationToken ct)
    {
        if (request.Verify is null)
        {
            await WalkRunAsync(ct);
            return;
        }

        if (await new Verification(checklist, reports, prompts, preflight, seams).PlanAsync(request.Verify, ct) is not { } plan)
            return;
        resumable = plan.Continued ?? await NewReportAsync(plan.Run, ct);
        await WalkLegsAsync(resumable, plan.Legs, ct);
    }

    private async Task WalkRunAsync(CancellationToken ct)
    {
        var named = request.Named;
        var device = await prompts.PickAsync("Device?", named is null ? checklist.Devices : DevicesOf(named), device => device.Name, ct);
        var unfinished = named is not null ? null : await new UnfinishedRuns(prompts, reports, checklist.Areas, seams.Clock).PickAsync(device.Id, ct);
        var history = new History(reports.Of(device.Id));
        var (report, selection) = unfinished is null
            ? await StartAsync(device, history, ct)
            : (unfinished, await ResumeAsync(unfinished, device, history, ct));
        await WalkLegsAsync(report, selection.Plan(checklist), ct);
    }

    private async Task WalkLegsAsync(RunReport report, IReadOnlyList<Leg> legs, CancellationToken ct)
    {
        var walk = new Walk(new RunAnswers(seams.Testbed, seams.Clock, notices.Add, report, legs), seams.Display.Ink);
        foreach (var leg in legs.Where(leg => leg.Condition is null && !walk.Answers.IsOver(leg)))
            await RunLegAsync(walk, leg, ct);
        foreach (var condition in checklist.Conditions)
            await RunPassAsync(walk, condition, [.. legs.Where(leg => leg.Condition == condition && !walk.Answers.IsOver(leg))], ct);
        report.Finish(RunReport.Now(seams.Clock));
        await SayNoticesAsync();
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
        var selection = request.Named is { } named
            ? new Selection(device.Id, Scope.Every, null, history) { CheckIds = named }
            : await PickSelectionAsync(device, history, ct);
        var run = new RunDetails(device, selection.Scope.Name, build) { Areas = selection.AreaIds, Checks = selection.CheckIds };
        resumable = await NewReportAsync(run, ct);
        return (resumable, selection);
    }

    private async Task<RunReport> NewReportAsync(RunDetails run, CancellationToken ct)
    {
        var last = reports.Of(run.Device.Id) is [.., var newest] ? newest : null;
        var os = await prompts.AskAsync("OS and version?", last?.Os ?? "", ct);
        var browser = await prompts.AskAsync("Browser and version (or the app)?", last?.Browser ?? "", ct);
        return reports.Start(run, os, browser, RunReport.Now(seams.Clock));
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
        if (report.Checks?.Intersect(checklist.Areas.SelectMany(area => area.Checks).Select(check => check.Id)).Any() == false)
            throw new ToolStopException($"{report.Path} has no check the checklist still has");
        resumable = report;
        await prompts.SayAsync($"Resuming {report.Path} ({scope.Name}{(areas is null ? "" : $"; {string.Join(", ", areas)}")}).\n");
        await preflight.ResumeAsync(report.Build, ct);
        return new Selection(device.Id, scope, areas, history) { CheckIds = report.Checks };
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
        if (await ChooseAsync(walk, () => walk.Views.Pass(condition), [Choice.Enter("start"), SkipPass], ct) == SkipPass)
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
                || await ChooseAsync(walk, () => walk.Views.Opening(leg), [Choice.Enter("start"), SkipArea], ct) != SkipArea)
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
        while (!walk.Answers.IsAnswered(leg))
        {
            if (toReset is null && !await SetUpAsync(leg, ct))
                return false;
            var entry = walk.Answers.EntriesOf(leg)[walk.Answers.NextIn(leg)];
            if (!await OpenStepAsync(walk, leg, leg.StepAt(leg.PositionOf(entry.Check.Key)), ct))
                return false;
            await AskCheckAsync(walk, entry, ct);
        }

        var isAsking = leg.IsOwnStart;
        while (isAsking)
            isAsking = await AskAnythingElseAsync(walk, leg, ct);
        return true;
    }

    private Task<bool> SetUpAsync(Leg leg, CancellationToken ct)
    {
        toReset = leg;
        return RunSetupAsync(leg.Area.Setup, ct);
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

    /// <summary>Runs a step's setup, unless it is the one the run stands at; <c>false</c> when it was given up.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="step">The step.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> OpenStepAsync(Walk walk, Leg leg, Step step, CancellationToken ct)
    {
        if (walk.IsAt(leg, step))
            return true;
        if (!await RunSetupAsync(step.Setup, ct))
            return false;
        walk.Shown = await ReadStepAsync(leg, step, ct);
        return true;
    }

    private async Task<ShownStep> ReadStepAsync(Leg leg, Step step, CancellationToken ct)
    {
        await using var links = new StringWriter();
        var cases = leg.CasesOf(step);
        if (cases.Count > 0)
            await seams.Testbed.RunAsync(["links", .. cases], links, ct);
        return new ShownStep(leg, step, links.ToString()) { HasRun = step.Command is null };
    }

    private async Task ResetAsync(CancellationToken ct)
    {
        var reset = toReset?.Area.Reset ?? [];
        toReset = null;
        foreach (var command in reset)
        {
            if (!await commands.RunAsync(command, ct))
            {
                var failure = $"the reset {Quoted(command)} failed";
                await seams.Error.WriteLineAsync(failure.AsMemory(), CancellationToken.None);
                notices.Add(failure);
                resetFailed = true;
            }
        }
    }

    private static string Quoted(IReadOnlyList<string> command) => JsonSerializer.Serialize(command);

    private async Task AskCheckAsync(Walk walk, Entry entry, CancellationToken ct)
    {
        var shown = walk.Shown!;
        var question = walk.Answers.QuestionOf(entry, shown.Commands);
        await AskAsync(
            walk,
            new View(
                hasDetails => walk.Views.Check(question, hasDetails, isSetUp: true),
                () => shown.HasRun ? CheckKeys(walk, entry, shown) : [Run, Skip],
                choice => TakeAsync(walk, choice, question, shown, ct))
            {
                Step = shown,
                HasDetails = true,
            },
            ct);
    }

    /// <summary>Asks "Anything else?" once; <c>false</c> when there is nothing.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="leg">The leg.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> AskAnythingElseAsync(Walk walk, Leg leg, CancellationToken ct)
    {
        var entry = new Entry(leg, Checks.AnythingElse(leg.Area), null);
        var question = walk.Answers.QuestionOf(entry, new StringBuilder());
        Choice? taken = null;
        await AskAsync(
            walk,
            new View(
                _ => walk.Views.AnythingElse(question, hasDetails: false),
                () => [.. FindingKeys(walk, entry), Done],
                async choice =>
                {
                    taken = choice;
                    return choice == Done || await AnswerAsync(walk, choice, question, ct);
                }),
            ct);
        return taken != Done;
    }

    /// <summary>Shows answers, each until it is left or changed, from <paramref name="visited"/> on.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="visited">The first; nothing without one.</param>
    /// <param name="ct">A signal.</param>
    private async Task VisitAsync(Walk walk, Entry? visited, CancellationToken ct)
    {
        while (visited is not null)
            visited = await (visited.IsAddition ? VisitAnythingElseAsync(walk, visited, ct) : VisitCheckAsync(walk, visited, ct));
    }

    private async Task<Entry?> VisitCheckAsync(Walk walk, Entry entry, CancellationToken ct)
    {
        var (leg, step) = (entry.Leg, entry.Leg.StepAt(entry.Leg.PositionOf(entry.Check.Key)));
        var shown = walk.IsAt(leg, step) ? walk.Shown! : await ReadStepAsync(leg, step, ct);
        var question = walk.Answers.QuestionOf(entry, shown.Commands);
        return await AskAsync(
            walk,
            new View(
                hasDetails => walk.Views.Check(question, hasDetails, toReset == leg),
                () => [.. CheckKeys(walk, entry, shown), Return],
                async choice => choice == Return || await TakeAsync(walk, choice, question, shown, ct))
            {
                Step = shown,
                HasDetails = true,
                Visited = entry,
            },
            ct);
    }

    private Task<Entry?> VisitAnythingElseAsync(Walk walk, Entry entry, CancellationToken ct)
    {
        var question = walk.Answers.QuestionOf(entry, new StringBuilder());
        return AskAsync(
            walk,
            new View(
                hasDetails => walk.Views.AnythingElse(question, hasDetails),
                () => [.. FindingKeys(walk, entry), Remove, Return],
                async choice =>
                {
                    if (choice == Remove)
                        walk.Answers.Remove(entry.Result!);
                    return choice == Remove || choice == Return || await AnswerAsync(walk, choice, question, ct);
                })
            {
                HasDetails = true,
                Visited = entry,
            },
            ct);
    }

    private static IReadOnlyList<Choice> CheckKeys(Walk walk, Entry entry, ShownStep shown)
        => entry.Check.Verifies is null
            ? [Choice.Enter(AnswerKinds.Ok), .. FindingKeys(walk, entry), Skip, .. StepKeys(shown)]
            : [Choice.Enter(AnswerKinds.Verifying(AnswerKinds.Ok)), StillThere, Skip, .. StepKeys(shown)];

    private static IReadOnlyList<Choice> FindingKeys(Walk walk, Entry entry)
        => walk.Answers.FindingsBeside(entry).Count > 0 ? [Finding, SameAs] : [Finding];

    private static IReadOnlyList<Choice> StepKeys(ShownStep shown)
    {
        IReadOnlyList<Choice> run = shown.Step.Command is null ? [] : [RunAgain];
        IReadOnlyList<Choice> timer = shown.Step.Wait > 0 ? [Choice.Timer(shown.Step.Wait)] : [];
        return [.. run, .. timer];
    }

    /// <summary>Asks for one of <paramref name="keys"/> at a view that is no question.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="rows">The view.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="ct">A signal.</param>
    private async Task<Choice> ChooseAsync(Walk walk, Func<IReadOnlyList<Row>> rows, IReadOnlyList<Choice> keys, CancellationToken ct)
    {
        var chosen = Choice.Stop;
        await AskAsync(
            walk,
            new View(
                _ => rows(),
                () => keys,
                choice =>
                {
                    chosen = choice;
                    return Task.FromResult(true);
                }),
            ct);
        return chosen;
    }

    /// <summary>
    /// Shows a view, and asks for its keys and those every view takes, until one leaves it. A visit from it comes back to it,
    /// or takes the place of the one it is.
    /// </summary>
    /// <param name="walk">The run.</param>
    /// <param name="view">The view.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The answer to visit in place of the view's own.</returns>
    private async Task<Entry?> AskAsync(Walk walk, View view, CancellationToken ct)
    {
        var hasDetails = false;
        while (true)
        {
            await prompts.ShowAsync([.. notices.Select(notice => new Row("", seams.Display.Ink.Warning(notice))), .. view.Rows(hasDetails)]);
            notices.Clear();
            await prompts.SayAsync(view.Step?.Printed ?? "");
            Choice choice;
            do
            {
                IReadOnlyList<Choice> last = walk.Answers.Before(view.Visited) is null ? [] : [Last];
                IReadOnlyList<Choice> details = view.HasDetails ? [Details] : [];
                choice = await prompts.ChooseAsync([.. view.Keys(), .. last, Overview, .. details, Choice.Stop], ct);
                if (!LeavesView(choice) && await view.TakeAsync(choice))
                    return null;
            }
            while (!LeavesView(choice));

            if (choice == Details)
            {
                hasDetails = !hasDetails;
                continue;
            }

            var next = choice == Last ? walk.Answers.Before(view.Visited) : await PickAsync(walk, ct);
            if (view.Visited is not null)
                return next ?? view.Visited;
            await VisitAsync(walk, next, ct);
        }
    }

    private static bool LeavesView(Choice choice) => choice == Last || choice == Overview || choice == Details;

    /// <summary>Shows the run's areas, and lets one answer be picked; <c>null</c> without one.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="ct">A signal.</param>
    private async Task<Entry?> PickAsync(Walk walk, CancellationToken ct)
    {
        while (true)
        {
            var sections = walk.Answers.Sections.ToList();
            var (section, finding) = await PickAsync(
                "Area, or finding as F1 (Enter goes back)?", walk.Views.Overview(), sections.ElementAtOrDefault, walk, ct);
            if (section is null)
                return finding;
            var answered = walk.Answers.EntriesOf(section).Select(entry => entry.Result is null ? null : entry).ToList();
            var (entry, other) = await PickAsync(
                "Answered check, or finding as F1 (Enter goes back)?", walk.Views.Entries(section), answered.ElementAtOrDefault, walk, ct);
            if (entry is not null)
                return entry;
            if (other is not null)
                return other;
        }
    }

    /// <summary>Shows a numbered list, and reads the number of one of its rows or of a finding.</summary>
    /// <typeparam name="T">What a row stands for.</typeparam>
    /// <param name="prompt">The question.</param>
    /// <param name="rows">The list.</param>
    /// <param name="at">The row at an index.</param>
    /// <param name="walk">The run.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The row or the finding; neither when the line was left.</returns>
    private async Task<(T? Row, Entry? Finding)> PickAsync<T>(
        string prompt, IReadOnlyList<Row> rows, Func<int, T?> at, Walk walk, CancellationToken ct)
        where T : class
    {
        await prompts.ShowAsync(rows);
        while (await LineAsync(prompt, ct) is { } line)
        {
            if (walk.Answers.FindingNamed(line) is { } finding)
                return (null, finding);
            if (NumberOf(line) is { } place && at(place - 1) is { } row)
                return (row, null);
        }

        return (null, null);
    }

    /// <summary>A line, or <c>null</c> when it was left empty or with Esc.</summary>
    /// <param name="prompt">The question.</param>
    /// <param name="ct">A signal.</param>
    private async Task<string?> LineAsync(string prompt, CancellationToken ct)
        => await prompts.EditAsync(prompt, "", ct) is { WentBack: false, Text: { Length: > 0 } text } ? text : null;

    private static int? NumberOf(string text)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>Does what a key of a check does; <c>false</c> when the check is still to be answered.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="shown">Its step.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> TakeAsync(Walk walk, Choice choice, Question question, ShownStep shown, CancellationToken ct)
    {
        if (choice != Run && choice != RunAgain)
            return await AnswerAsync(walk, choice, question, ct);
        if (await commands.RunAsync(shown.Step.Command!, shown.Commands, ct))
            shown.HasRun = true;
        else
            await prompts.SayAsync("  the command failed; r tries again\n");
        return false;
    }

    /// <summary>Records the answer <paramref name="choice"/> makes; <c>false</c> when Esc went back to the choice.</summary>
    /// <param name="walk">The run.</param>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> AnswerAsync(Walk walk, Choice choice, Question question, CancellationToken ct)
    {
        var draft = question.Draft;
        var answer = new Answer(AnswerKinds.Ok);
        IReadOnlyList<string> images = [];
        IReadOnlyList<Func<Task<bool>>> steps = choice switch
        {
            _ when choice == Finding || choice == StillThere => [FindingAsync, ImagesAsync],
            _ when choice == SameAs => [SameAsAsync],
            _ when choice == Skip => [ReasonAsync],
            _ => [],
        };
        if (!await StepThroughAsync(steps))
            return false;
        await walk.Answers.RecordAsync(question, answer, images, ct);
        return true;

        async Task<bool> FindingAsync()
        {
            Line line;
            do
            {
                line = await prompts.EditAsync("What is wrong?", draft.Finding, ct);
                draft.Finding = line.Text;
            }
            while (!line.WentBack && string.IsNullOrWhiteSpace(line.Text));

            answer = new Answer(AnswerKinds.Finding) { Finding = line.Text.Trim() };
            return !line.WentBack;
        }

        async Task<bool> ImagesAsync()
        {
            (images, var left) = await prompts.FilesAsync(
                "Images (drag them in, Enter when done; they move beside the report)?", draft.Images, settings.Home, ct);
            if (left is null)
                return true;
            draft.Images = left;
            return false;
        }

        async Task<bool> SameAsAsync()
        {
            var findings = walk.Answers.FindingsBeside(question.Entry);
            await prompts.SayAsync(string.Concat(findings.Select(finding => $"  {Result.NameOf(finding.Number!.Value)} {finding.Finding}\n")));
            while (await LineAsync("Same as which finding (its number)?", ct) is { } line)
            {
                if (findings.FirstOrDefault(finding => finding.IsNamed(line) || finding.Number == NumberOf(line)) is { } same)
                {
                    answer = new Answer(AnswerKinds.Finding) { SameAs = same.Number };
                    return true;
                }
            }

            return false;
        }

        async Task<bool> ReasonAsync()
        {
            var line = await prompts.EditAsync("Why (optional)?", draft.Reason, ct);
            draft.Reason = line.Text;
            answer = new Answer(AnswerKinds.Skip) { Reason = line.Text.Length == 0 ? null : line.Text };
            return !line.WentBack;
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

    private Task SayNoticesAsync() => prompts.SayAsync(string.Concat(notices.Select(notice => $"\n{notice}\n")));

    /// <summary>A run being walked.</summary>
    /// <param name="answers">Its answers.</param>
    /// <param name="ink">Colours its views.</param>
    private sealed class Walk(RunAnswers answers, Ink ink)
    {
        public RunAnswers Answers => answers;

        public Views Views { get; } = new(ink, answers);

        /// <summary>The step the run stands at.</summary>
        public ShownStep? Shown { get; set; }

        public bool IsAt(Leg leg, Step step) => Shown?.Leg == leg && ReferenceEquals(Shown.Step, step);
    }

    /// <summary>A view of the run and what its own keys do.</summary>
    /// <param name="Rows">What it shows, with its details or not.</param>
    /// <param name="Keys">Its keys.</param>
    /// <param name="TakeAsync">Does what a key does; whether that leaves the view.</param>
    private sealed record View(Func<bool, IReadOnlyList<Row>> Rows, Func<IReadOnlyList<Choice>> Keys, Func<Choice, Task<bool>> TakeAsync)
    {
        /// <summary>The step whose output stands under it.</summary>
        public ShownStep? Step { get; init; }

        public bool HasDetails { get; init; }

        /// <summary>The answer it shows again; <c>null</c> where the run stands.</summary>
        public Entry? Visited { get; init; }
    }

    /// <summary>A step as it was opened.</summary>
    /// <param name="Leg">Its leg.</param>
    /// <param name="Step">The step.</param>
    /// <param name="Links">What the testbed says of its cases.</param>
    private sealed record ShownStep(Leg Leg, Step Step, string Links)
    {
        /// <summary>Its command ran, or it has none.</summary>
        public bool HasRun { get; set; }

        /// <summary>Its command's runs, and their output.</summary>
        public StringBuilder Commands { get; } = new();

        /// <summary>What the testbed printed for it so far.</summary>
        public string Printed => $"{Links}{Commands}";
    }
}
