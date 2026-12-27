using Anichron.Tools.Terminal;
using System.Text;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>A check as it was shown, until its answer is recorded.</summary>
/// <param name="Check">The check.</param>
/// <param name="Name">What its log and images are named for.</param>
/// <param name="ShownAt">When it was shown.</param>
/// <param name="Draft">What was typed for it so far.</param>
internal sealed record Question(Check Check, string Name, string ShownAt, Draft Draft)
{
    /// <summary>The testbed commands run for it, and their output.</summary>
    public StringBuilder Commands { get; } = new();
}

/// <summary>
/// Records one area's answers, and takes them back, last first; a resumed run's are there to take back too. An issue or
/// note moves its images beside the report. Every answer but ok, and an ok to a check whose command ran, saves the commands'
/// output and the testbed's logs from when its check was shown.
/// </summary>
internal sealed class AreaAnswers
{
    private readonly ITestbed testbed;
    private readonly TimeProvider clock;
    private readonly Prompts prompts;
    private readonly RunReport report;
    private readonly Stack<Recorded> recorded;
    private readonly Dictionary<string, Draft> drafts = [];

    /// <summary>Takes up what <paramref name="report"/> holds of the area, but for the checks of an area skipped whole.</summary>
    /// <param name="testbed">Its status and logs go with an answer.</param>
    /// <param name="clock">When a check was shown and answered.</param>
    /// <param name="prompts">Says what could not be read or moved.</param>
    /// <param name="report">The run's report.</param>
    /// <param name="plan">The area.</param>
    public AreaAnswers(ITestbed testbed, TimeProvider clock, Prompts prompts, RunReport report, AreaPlan plan)
    {
        (this.testbed, this.clock, this.prompts, this.report, Plan) = (testbed, clock, prompts, report, plan);
        recorded = new(report.Results
            .Where(result => result.Area == plan.Area.Id && result.Reason != Answer.AreaSkipped)
            .OrderBy(result => result.AnsweredAt, StringComparer.Ordinal)
            .ThenBy(result => plan.PositionOf(result.Id))
            .Select(result => new Recorded(result, [.. result.Images.Select(image => new MovedImage(null, image))])));
    }

    public AreaPlan Plan { get; }

    public bool CanUndo => recorded.Count > 0;

    /// <summary>The position of the first check without an answer, from <paramref name="position"/> on.</summary>
    /// <param name="position">Where to start.</param>
    public int NextFrom(int position) => Plan.NextFrom(position, report.AnsweredIds);

    /// <summary>The check at <paramref name="position"/>, shown now.</summary>
    /// <param name="position">Its position in the area.</param>
    public Question QuestionAt(int position) => new(Plan.Checks[position], Plan.Checks[position].Id, RunReport.Now(clock), DraftOf(Plan.Checks[position].Id));

    /// <summary>"Anything else?", shown now and numbered after the answers it already has.</summary>
    public Question AnythingElse()
    {
        var check = Checks.AnythingElse(Plan.Area.Id);
        var name = NameOf(check.Id);
        return new(check, name, RunReport.Now(clock), DraftOf(name));
    }

    private string NameOf(string id)
        => id == Checks.AnythingElse(Plan.Area.Id).Id ? $"{id}-{report.Results.Count(result => result.Id == id) + 1}" : id;

    private Draft DraftOf(string name)
    {
        if (!drafts.TryGetValue(name, out var draft))
            drafts[name] = draft = new Draft();
        return draft;
    }

    private string FreeName(Question question, int number, string extension)
    {
        while (File.Exists(Path.Combine(report.Folder, Name())))
            number++;
        return Name();

        string Name() => $"{report.Stem}/{question.Name}-{number}{extension}";
    }

    public async Task RecordAsync(Question question, Answer answer, IReadOnlyList<string> images, CancellationToken ct)
    {
        var at = RunReport.Now(clock);
        var status = await StatusAsync(ct);
        string? log = null;
        List<MovedImage> moved = [];
        if (answer.Kind != AnswerKinds.Ok || question.Commands.Length > 0)
        {
            Directory.CreateDirectory(Path.Combine(report.Folder, report.Stem));
            log = await SaveLogAsync(question, at, ct);
            foreach (var image in images)
            {
                moved.Add(new MovedImage(image, FreeName(question, moved.Count + 1, ExtensionOf(Path.GetFileName(image)))));
                File.Move(image, Path.Combine(report.Folder, moved[^1].To));
            }
        }

        var evidence = new Evidence(question.ShownAt, log, [.. moved.Select(image => image.To)]);
        var result = Result.Of(Plan.Area.Id, question.Check, answer, evidence, status, at);
        report.Add(result);
        drafts.Remove(question.Name);
        recorded.Push(new Recorded(result, moved));
    }

    /// <summary>Ends the area with a skip for each check it has not answered.</summary>
    /// <param name="ct">A signal.</param>
    public async Task SkipRestAsync(CancellationToken ct)
    {
        var answered = report.AnsweredIds;
        var status = await StatusAsync(ct);
        var at = RunReport.Now(clock);
        var skip = new Answer(AnswerKinds.Skip) { Reason = Answer.AreaSkipped };
        report.EndArea(
            Plan.Area.Id,
            [.. Plan.Checks.Where(check => !answered.Contains(check.Id)).Select(check => Result.Of(Plan.Area.Id, check, skip, null, status, at))]);
    }

    /// <summary>
    /// Takes the last answer back, with its log; its images go back where they came from, unless they were moved before a
    /// resume or their place is taken. Its text and the images that went back are its check's next draft.
    /// </summary>
    public async Task UndoAsync()
    {
        var (result, images) = recorded.Pop();
        report.Remove(result);
        if (result.Log is not null)
            File.Delete(Path.Combine(report.Folder, result.Log));
        var back = new List<string>();
        foreach (var (from, to) in images)
        {
            var at = Path.Combine(report.Folder, to);
            if (from is null)
                await prompts.SayAsync($"  {at} stays beside the report\n");
            else if (TryMove(at, from))
                back.Add(from);
            else
                await prompts.SayAsync($"  {from} stays at {at}\n");
        }

        drafts[NameOf(result.Id)] = Draft.Of(result, back);
        await prompts.SayAsync($"  took back {result.Id}: {result.Answer}\n");
    }

    private async Task<string> SaveLogAsync(Question question, string at, CancellationToken ct)
    {
        var log = $"{report.Stem}/{question.Name}.log";
        var (read, logs) = await testbed.LogsAsync(question.ShownAt, at, ct);
        await File.WriteAllTextAsync(
            Path.Combine(report.Folder, log),
            $"{question.Commands}$ scripts/testbed.sh logs {question.ShownAt} {at}\n{logs}{(read ? "" : "(the testbed's logs could not be read)\n")}",
            ct);
        return log;
    }

    private async Task<JsonObject?> StatusAsync(CancellationToken ct)
    {
        var status = await testbed.StatusAsync(ct);
        if (status is null)
            await prompts.SayAsync("  the testbed's status could not be read; recorded without its knobs and build\n");
        return status;
    }

    private static string ExtensionOf(string file) => file.Contains('.', StringComparison.Ordinal) ? file[file.LastIndexOf('.')..] : "";

    private static bool TryMove(string from, string to)
    {
        try
        {
            File.Move(from, to);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private sealed record MovedImage(string? From, string To);

    private sealed record Recorded(Result Result, IReadOnlyList<MovedImage> Images);
}
