using System.Text;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>A check as it was shown, until its answer is recorded.</summary>
/// <param name="Check">The check.</param>
/// <param name="Name">What its log and images are named for.</param>
/// <param name="ShownAt">When it was shown.</param>
internal sealed record Question(Check Check, string Name, string ShownAt)
{
    /// <summary>The testbed commands run for it, and their output.</summary>
    public StringBuilder Commands { get; } = new();
}

/// <summary>
/// Records one area's answers, and takes them back, last first; a resumed run's are there to take back too. An issue or
/// note moves its images beside the report, and every answer but ok saves the testbed's logs from when its check was shown.
/// </summary>
internal sealed class AreaAnswers
{
    private readonly WizardSeams seams;
    private readonly Prompts prompts;
    private readonly RunReport report;
    private readonly AreaPlan plan;
    private readonly Stack<Recorded> recorded;

    /// <summary>Takes up what <paramref name="report"/> holds of the area, but for the checks of an area skipped whole.</summary>
    /// <param name="seams">The testbed and the clock.</param>
    /// <param name="prompts">Says what could not be read or moved.</param>
    /// <param name="report">The run's report.</param>
    /// <param name="plan">The area.</param>
    public AreaAnswers(WizardSeams seams, Prompts prompts, RunReport report, AreaPlan plan)
    {
        (this.seams, this.prompts, this.report, this.plan) = (seams, prompts, report, plan);
        recorded = new(report.Results
            .Where(result => result.Area == plan.Area.Id && result.Reason != Answer.AreaSkipped)
            .OrderBy(result => result.AnsweredAt, StringComparer.Ordinal)
            .ThenBy(result => plan.PositionOf(result.Id))
            .Select(result => new Recorded(result, [.. result.Images.Select(image => new MovedImage(null, image))])));
    }

    public bool CanUndo => recorded.Count > 0;

    public Question Show(Check check, string name) => new(check, name, RunReport.Now(seams.Clock));

    public async Task RecordAsync(Question question, Answer answer, IReadOnlyList<string> images, CancellationToken ct)
    {
        var at = RunReport.Now(seams.Clock);
        var status = await StatusAsync(ct);
        string? log = null;
        List<MovedImage> moved = [];
        if (answer.Kind != AnswerKinds.Ok)
        {
            Directory.CreateDirectory(Path.Combine(report.Folder, report.Stem));
            log = await SaveLogAsync(question, at, ct);
            foreach (var image in images)
            {
                moved.Add(new MovedImage(image, $"{report.Stem}/{question.Name}-{moved.Count + 1}{ExtensionOf(Path.GetFileName(image))}"));
                File.Move(image, Path.Combine(report.Folder, moved[^1].To));
            }
        }

        var evidence = new Evidence(question.ShownAt, log, [.. moved.Select(image => image.To)]);
        var result = Result.Of(plan.Area.Id, question.Check, answer, evidence, status, at);
        report.Add(result);
        recorded.Push(new Recorded(result, moved));
    }

    /// <summary>Ends the area with a skip for each check it has not answered.</summary>
    /// <param name="ct">A signal.</param>
    public async Task SkipRestAsync(CancellationToken ct)
    {
        var answered = report.AnsweredIds;
        var status = await StatusAsync(ct);
        var at = RunReport.Now(seams.Clock);
        var skip = new Answer(AnswerKinds.Skip) { Reason = Answer.AreaSkipped };
        report.EndArea(
            plan.Area.Id,
            [.. plan.Checks.Where(check => !answered.Contains(check.Id)).Select(check => Result.Of(plan.Area.Id, check, skip, null, status, at))]);
    }

    /// <summary>
    /// Takes the last answer back, with its log; its images go back where they came from, unless they were moved before a
    /// resume or their place is taken.
    /// </summary>
    /// <returns>The position to ask again from.</returns>
    public async Task<int> UndoAsync()
    {
        var (result, images) = recorded.Pop();
        report.Remove(result);
        if (result.Log is not null)
            File.Delete(Path.Combine(report.Folder, result.Log));
        foreach (var (from, to) in images)
        {
            var at = Path.Combine(report.Folder, to);
            if (from is null)
                await prompts.SayAsync($"  {at} stays beside the report\n");
            else if (!TryMove(at, from))
                await prompts.SayAsync($"  {from} stays at {at}\n");
        }

        await prompts.SayAsync($"  took back {result.Id}: {result.Answer}\n");
        return plan.PositionOf(result.Id);
    }

    private async Task<string> SaveLogAsync(Question question, string at, CancellationToken ct)
    {
        var log = $"{report.Stem}/{question.Name}.log";
        var (read, logs) = await seams.Testbed.LogsAsync(question.ShownAt, at, ct);
        await File.WriteAllTextAsync(
            Path.Combine(report.Folder, log),
            $"{question.Commands}$ scripts/testbed.sh logs {question.ShownAt} {at}\n{logs}{(read ? "" : "(the testbed's logs could not be read)\n")}",
            ct);
        return log;
    }

    private async Task<JsonObject?> StatusAsync(CancellationToken ct)
    {
        var status = await seams.Testbed.StatusAsync(ct);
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
