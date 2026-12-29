using Anichron.Tools.Terminal;
using System.Text;

namespace Anichron.Tools.HandsOn;

/// <summary>
/// Shows a run's views (<see cref="Views"/>), each over the one before, and does what their keys do. From any of them, the
/// last answer or one picked in the overview can be visited and changed; leaving a visit goes back to where the run stands.
/// </summary>
/// <param name="prompts">What it shows and asks.</param>
/// <param name="ink">Colours it.</param>
/// <param name="answers">The run's answers.</param>
/// <param name="notices">What the next view says first; emptied then.</param>
/// <param name="commands">Runs a step's command.</param>
/// <param name="answering">Reads an answer.</param>
/// <param name="isSetUp">Whether a leg is set up on the testbed.</param>
internal sealed class RunScreen(
    Prompts prompts, Ink ink, RunAnswers answers, List<string> notices, TestbedCommands commands, AnswerPrompts answering, Func<Leg, bool> isSetUp)
{
    private readonly Views views = new(ink, answers);

    /// <summary>The step the run stands at.</summary>
    private ShownStep? current;

    private static Choice Last => new('b', "last answer");

    private static Choice Overview => new('a', "areas");

    private static Choice Details => new('d', "details");

    private static Choice Return => new('c', "continue the run") { TakesEscape = true };

    private static Choice Remove => new('x', "remove");

    private static Choice Done => Choice.Enter("done");

    private static Choice Run => new('r', "run");

    private static Choice RunAgain => new('r', "run again");

    /// <summary>Whether the run stands at a step.</summary>
    /// <param name="leg">The step's leg.</param>
    /// <param name="step">The step.</param>
    public bool IsAt(Leg leg, Step step) => current?.Leg == leg && ReferenceEquals(current.Step, step);

    /// <summary>Goes on to a step, whose checks are asked next.</summary>
    /// <param name="leg">The step's leg.</param>
    /// <param name="step">The step.</param>
    /// <param name="setup">What the testbed printed when it was set up.</param>
    /// <param name="ct">A signal.</param>
    public async Task GoToAsync(Leg leg, Step step, string setup, CancellationToken ct) => current = await ReadStepAsync(leg, step, setup, ct);

    /// <summary>Asks for one of <paramref name="keys"/> at a view that is no question.</summary>
    /// <param name="rows">The view.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="ct">A signal.</param>
    public async Task<Choice> ChooseAsync(Func<Views, IReadOnlyList<Row>> rows, IReadOnlyList<Choice> keys, CancellationToken ct)
    {
        var chosen = Choice.Stop;
        await ShowAsync(
            new View(
                _ => rows(views),
                () => keys,
                choice =>
                {
                    chosen = choice;
                    return Task.FromResult(true);
                }),
            ct);
        return chosen;
    }

    /// <summary>Asks a check of the step the run stands at, until it is answered.</summary>
    /// <param name="entry">The check.</param>
    /// <param name="ct">A signal.</param>
    public async Task AskCheckAsync(Entry entry, CancellationToken ct)
    {
        var shown = current!;
        var question = answers.QuestionOf(entry, shown.Commands);
        await ShowAsync(
            new View(
                hasDetails => views.Check(question, hasDetails, isSetUp: true),
                () => shown.HasRun ? CheckKeys(entry, shown) : [Run, AnswerPrompts.Skip],
                choice => TakeAsync(choice, question, shown, ct))
            {
                Step = shown,
                HasDetails = true,
            },
            ct);
    }

    /// <summary>Asks "Anything else?" until there is nothing.</summary>
    /// <param name="leg">The leg.</param>
    /// <param name="ct">A signal.</param>
    public async Task AskAnythingElseAsync(Leg leg, CancellationToken ct)
    {
        var entry = new Entry(leg, Checks.AnythingElse(leg.Area), null);
        Choice? taken = null;
        while (taken != Done)
        {
            var question = answers.QuestionOf(entry, new StringBuilder());
            await ShowAsync(
                new View(
                    _ => views.AnythingElse(question, hasDetails: false),
                    () => [.. AnswerPrompts.FindingKeys(answers.FindingsBeside(entry)), Done],
                    async choice =>
                    {
                        taken = choice;
                        return choice == Done || await AnswerAsync(choice, question, ct);
                    }),
                ct);
        }
    }

    /// <summary>Shows answers, each until it is left or changed, from <paramref name="visited"/> on.</summary>
    /// <param name="visited">The first; nothing without one.</param>
    /// <param name="ct">A signal.</param>
    private async Task VisitAsync(Entry? visited, CancellationToken ct)
    {
        while (visited is not null)
            visited = await (visited.IsAddition ? VisitAnythingElseAsync(visited, ct) : VisitCheckAsync(visited, ct));
    }

    private async Task<Entry?> VisitCheckAsync(Entry entry, CancellationToken ct)
    {
        var (leg, step) = (entry.Leg, entry.Leg.StepOf(entry.Check));
        var shown = IsAt(leg, step) ? current! : await ReadStepAsync(leg, step, "", ct);
        var question = answers.QuestionOf(entry, shown.Commands);
        return await ShowAsync(
            new View(
                hasDetails => views.Check(question, hasDetails, isSetUp(leg)),
                () => [.. CheckKeys(entry, shown), Return],
                async choice => choice == Return || await TakeAsync(choice, question, shown, ct))
            {
                Step = shown,
                HasDetails = true,
                Visited = entry,
            },
            ct);
    }

    private Task<Entry?> VisitAnythingElseAsync(Entry entry, CancellationToken ct)
    {
        var question = answers.QuestionOf(entry, new StringBuilder());
        return ShowAsync(
            new View(
                hasDetails => views.AnythingElse(question, hasDetails),
                () => [.. AnswerPrompts.FindingKeys(answers.FindingsBeside(entry)), Remove, Return],
                async choice =>
                {
                    if (choice == Remove)
                        answers.Remove(entry.Result!);
                    return choice == Remove || choice == Return || await AnswerAsync(choice, question, ct);
                })
            {
                HasDetails = true,
                Visited = entry,
            },
            ct);
    }

    private IReadOnlyList<Choice> CheckKeys(Entry entry, ShownStep shown)
    {
        IReadOnlyList<Choice> run = shown.Step.Command is null ? [] : [RunAgain];
        IReadOnlyList<Choice> timer = shown.Step.Wait > 0 ? [Choice.Timer(shown.Step.Wait)] : [];
        return [.. AnswerPrompts.KeysOf(entry.Check, answers.FindingsBeside(entry)), .. run, .. timer];
    }

    /// <summary>
    /// Shows a view, and asks for its keys and those every view takes, until one leaves it. A visit from it comes back to it,
    /// or takes the place of the one it is.
    /// </summary>
    /// <param name="view">The view.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The answer to visit in place of the view's own.</returns>
    private async Task<Entry?> ShowAsync(View view, CancellationToken ct)
    {
        var hasDetails = false;
        while (true)
        {
            await prompts.ShowAsync([.. notices.Select(notice => new Row("", ink.Warning(notice))), .. view.Rows(hasDetails)]);
            notices.Clear();
            await prompts.SayAsync(view.Step?.Printed ?? "");
            Choice choice;
            do
            {
                IReadOnlyList<Choice> last = answers.Before(view.Visited) is null ? [] : [Last];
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

            var next = choice == Last ? answers.Before(view.Visited) : await PickAsync(ct);
            if (view.Visited is not null)
                return next ?? view.Visited;
            await VisitAsync(next, ct);
        }
    }

    private static bool LeavesView(Choice choice) => choice == Last || choice == Overview || choice == Details;

    /// <summary>Shows the run's areas, and lets one answer be picked; <c>null</c> without one.</summary>
    /// <param name="ct">A signal.</param>
    private async Task<Entry?> PickAsync(CancellationToken ct)
    {
        while (true)
        {
            var sections = answers.Sections.ToList();
            var (section, finding) = await PickAsync("Area, or finding as F1 (Enter goes back)?", views.Overview(), sections.ElementAtOrDefault, ct);
            if (section is null)
                return finding;
            var answered = answers.EntriesOf(section).Select(entry => entry.Result is null ? null : entry).ToList();
            var (entry, other) = await PickAsync(
                "Answered check, or finding as F1 (Enter goes back)?", views.Entries(section), answered.ElementAtOrDefault, ct);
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
    /// <param name="ct">A signal.</param>
    /// <returns>The row or the finding; neither when the line was left.</returns>
    private async Task<(T? Row, Entry? Finding)> PickAsync<T>(string prompt, IReadOnlyList<Row> rows, Func<int, T?> at, CancellationToken ct)
        where T : class
    {
        await prompts.ShowAsync(rows);
        while (await prompts.LineAsync(prompt, ct) is { } line)
        {
            if (answers.FindingNamed(line) is { } finding)
                return (null, finding);
            if (Prompts.NumberOf(line) is { } place && at(place - 1) is { } row)
                return (row, null);
        }

        return (null, null);
    }

    /// <summary>Does what a key of a check does; <c>false</c> when the check is still to be answered.</summary>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="shown">Its step.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> TakeAsync(Choice choice, Question question, ShownStep shown, CancellationToken ct)
    {
        if (choice != Run && choice != RunAgain)
            return await AnswerAsync(choice, question, ct);
        if (await commands.RunAsync(shown.Step.Command!, shown.Commands, ct))
            shown.HasRun = true;
        else
            await prompts.SayAsync("  the command failed; r tries again\n");
        return false;
    }

    /// <summary>Records the answer <paramref name="choice"/> makes; <c>false</c> when Esc went back to the choice.</summary>
    /// <param name="choice">The key pressed.</param>
    /// <param name="question">The check.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> AnswerAsync(Choice choice, Question question, CancellationToken ct)
    {
        if (await answering.AskAsync(choice, question.Draft, answers.FindingsBeside(question.Entry), ct) is not { } typed)
            return false;
        await answers.RecordAsync(question, typed.Answer, typed.Images, ct);
        return true;
    }

    private async Task<ShownStep> ReadStepAsync(Leg leg, Step step, string setup, CancellationToken ct)
        => new(leg, step, setup + await commands.LinksAsync(leg.CasesOf(step), ct)) { HasRun = step.Command is null };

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
    /// <param name="Opening">What the testbed printed when it was set up, and says of its cases.</param>
    private sealed record ShownStep(Leg Leg, Step Step, string Opening)
    {
        /// <summary>Its command ran, or it has none.</summary>
        public bool HasRun { get; set; }

        /// <summary>Its command's runs, and their output.</summary>
        public StringBuilder Commands { get; } = new();

        /// <summary>What the testbed printed for it so far.</summary>
        public string Printed => $"{Opening}{Commands}";
    }
}
