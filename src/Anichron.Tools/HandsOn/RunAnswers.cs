using System.Text;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>A check of a run, or an answer to an area's "Anything else?".</summary>
/// <param name="Leg">The leg it is asked in.</param>
/// <param name="Check">The check.</param>
/// <param name="Result">Its answer; <c>null</c> before it has one.</param>
internal sealed record Entry(Leg Leg, Check Check, Result? Result)
{
    /// <summary>Whether it was added at the area's "Anything else?", and is no check the leg asks.</summary>
    public bool IsAddition => Check.Key == Checks.AnythingElse(Leg.Area).Id;

    /// <summary>Whether the leg asks it; not so an addition, nor an answer whose check has left the plan.</summary>
    public bool IsPlanned => Leg.Checks.Contains(Check);
}

/// <summary>An entry as it was shown, until its answer is recorded.</summary>
/// <param name="Entry">The entry; its answer is the one a new answer replaces.</param>
/// <param name="ShownAt">When it was shown.</param>
/// <param name="Draft">What was typed for it so far.</param>
/// <param name="Commands">The testbed commands run for its step, and their output.</param>
internal sealed record Question(Entry Entry, string ShownAt, Draft Draft, StringBuilder Commands);

/// <summary>
/// A run's answers, over its report. A finding moves its images beside the report. Every answer but ok, and an ok to a
/// check whose step's command ran, saves the commands' output and the testbed's logs from when its check was shown.
/// </summary>
/// <param name="testbed">Its status and logs go with an answer.</param>
/// <param name="clock">When a check was shown and answered.</param>
/// <param name="tell">Says what could not be read or moved.</param>
/// <param name="report">The run's report.</param>
/// <param name="legs">What the run asks, in order.</param>
internal sealed class RunAnswers(ITestbed testbed, TimeProvider clock, Action<string> tell, RunReport report, IReadOnlyList<Leg> legs)
{
    private readonly Dictionary<string, Draft> drafts = [];

    /// <summary>Where each image moved since the run went on came from.</summary>
    private readonly Dictionary<string, string> origins = [];

    /// <summary>The run's legs, then one for each area that only answers of the report still name.</summary>
    private readonly IReadOnlyList<Leg> sections =
    [
        .. legs,
        .. report.Results.Select(result => result.Area).OfType<string>().Distinct()
            .Where(area => legs.All(leg => leg.Area.Id != area))
            .Select(area => new Leg(Area.Gone(area), null, [])),
    ];

    public RunReport Report => report;

    /// <summary>The legs the run has something to show for, in order.</summary>
    public IEnumerable<Leg> Sections => sections.Where(leg => EntriesOf(leg).Count > 0);

    /// <summary>What was asked and answered, by when; answers of one time in the run's order.</summary>
    private IEnumerable<Entry> Answered
        => sections.SelectMany(EntriesOf).Where(entry => entry.Result is { IsSkippedWhole: false }).OrderBy(entry => entry.Result!.AnsweredAt, StringComparer.Ordinal);

    /// <summary>A leg's checks, then its answers to "Anything else?", then those whose check has left the plan.</summary>
    /// <param name="leg">The leg.</param>
    public IReadOnlyList<Entry> EntriesOf(Leg leg)
    {
        var results = report.Results.ToLookup(result => result.Key);
        var anythingElse = Checks.AnythingElse(leg.Area);
        return
        [
            .. leg.Checks.Select(check => new Entry(leg, check, results[check.Key].FirstOrDefault())),
            .. leg.IsOwnStart ? results[anythingElse.Id].Select(result => new Entry(leg, anythingElse, result)) : [],
            .. report.Results.Where(result => LegOfUnplanned(result) == leg).Select(result => new Entry(leg, result.AsCheck(), result)),
        ];
    }

    /// <summary>
    /// The leg that lists an answer whose check has left the plan: its condition's in its area, or else its area's own;
    /// <c>null</c> for any other answer. One that verifies a finding is left out: a run has answered its check since.
    /// </summary>
    /// <param name="result">The answer.</param>
    private Leg? LegOfUnplanned(Result result)
    {
        if (result.Verifies is not null || Checks.IsAnythingElse(result.Id) || legs.Any(leg => leg.Checks.Any(check => check.Key == result.Key)))
            return null;
        var beside = sections.Where(leg => leg.Area.Id == result.Area).ToList();
        return beside.Find(leg => leg.Condition?.Id == result.Needs) ?? beside.Find(leg => leg.Condition is null);
    }

    /// <summary>The last answer given before <paramref name="entry"/>'s; the last of all when it is <c>null</c>.</summary>
    /// <param name="entry">An answered entry.</param>
    public Entry? Before(Entry? entry) => Answered.TakeWhile(other => other.Result != entry?.Result).LastOrDefault();

    /// <summary>The entry of the finding a text names.</summary>
    /// <param name="text">The text.</param>
    public Entry? FindingNamed(string text) => sections.SelectMany(EntriesOf).FirstOrDefault(entry => entry.Result?.IsNamed(text) == true);

    /// <summary>The findings <paramref name="entry"/> may repeat, newest first.</summary>
    /// <param name="entry">The entry.</param>
    public IReadOnlyList<Result> FindingsBeside(Entry entry) => [.. report.Findings.Where(finding => finding != entry.Result)];

    /// <summary>Whether the run goes past a leg: it was ended, or it has nothing left to ask and no answer.</summary>
    /// <param name="leg">The leg.</param>
    public bool IsOver(Leg leg) => leg.IsOwnStart
        ? report.IsAreaDone(leg.Area.Id) || (IsAnswered(leg) && !Own(leg).Any())
        : IsAnswered(leg);

    /// <summary>Whether each check of a leg has an answer.</summary>
    /// <param name="leg">The leg.</param>
    public bool IsAnswered(Leg leg) => NextIn(leg) == leg.Checks.Count;

    /// <summary>The position of a leg's first check without an answer.</summary>
    /// <param name="leg">The leg.</param>
    public int NextIn(Leg leg) => leg.FirstWithout(report.AnsweredKeys);

    /// <summary>An entry, shown now.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="commands">What its step's commands printed so far.</param>
    public Question QuestionOf(Entry entry, StringBuilder commands) => new(entry, RunReport.Now(clock), DraftOf(entry), commands);

    public async Task RecordAsync(Question question, Answer answer, IReadOnlyList<string> images, CancellationToken ct)
    {
        var (leg, check, old) = question.Entry;
        drafts.Remove(check.Key);
        if (old?.Answer == answer.Kind)
        {
            Change(old, answer, images);
            return;
        }

        var at = RunReport.Now(clock);
        var status = await StatusAsync(ct);
        string? log = null;
        IReadOnlyList<string> attached = [];
        if (answer.Kind != AnswerKinds.Ok || question.Commands.Length > 0)
        {
            Directory.CreateDirectory(Path.Combine(report.Folder, report.Stem));
            log = await SaveLogAsync(question, at, ct);
            attached = [.. images.Select(image => TakeIn(image, log))];
        }

        var result = Result.Of(leg.Area.Id, check, answer, new Evidence(question.ShownAt, log, attached), status, at);
        if (old is null)
            report.Add(result);
        else
            Discard(old, report.Replace(old, result), log);
    }

    /// <summary>Takes an answer to "Anything else?" out.</summary>
    /// <param name="result">The answer.</param>
    public void Remove(Result result) => Discard(result, report.Replace(result, null), null);

    /// <summary>Ends a leg with a skip for each check it has not answered; an area's first leg ends the area.</summary>
    /// <param name="leg">The leg.</param>
    /// <param name="reason">Why each was skipped.</param>
    /// <param name="ct">A signal.</param>
    public async Task SkipRestAsync(Leg leg, string reason, CancellationToken ct)
    {
        var answered = report.AnsweredKeys;
        var status = await StatusAsync(ct);
        var at = RunReport.Now(clock);
        var skip = new Answer(AnswerKinds.Skip) { Reason = reason };
        IReadOnlyList<Result> skipped =
            [.. leg.Checks.Where(check => !answered.Contains(check.Key)).Select(check => Result.Of(leg.Area.Id, check, skip, null, status, at))];
        if (leg.IsOwnStart)
            report.EndArea(leg.Area.Id, skipped);
        else
            report.Add(skipped);
    }

    private IEnumerable<Result> Own(Leg leg) => report.Results.Where(result => result.Area == leg.Area.Id && result.Needs == leg.Condition?.Id);

    private Draft DraftOf(Entry entry)
    {
        if (entry.Result is { } given)
            return Draft.Of(given, report.Folder);
        if (!drafts.TryGetValue(entry.Check.Key, out var draft))
            drafts[entry.Check.Key] = draft = new Draft();
        return draft;
    }

    private void Change(Result result, Answer answer, IReadOnlyList<string> images)
    {
        if (answer.SameAs is not null)
        {
            report.Repeat(result, answer);
            return;
        }

        Directory.CreateDirectory(Path.Combine(report.Folder, report.Stem));
        var kept = result.Images.ToLookup(image => Path.Combine(report.Folder, image));
        var now = images.Select(image => kept[image].FirstOrDefault() ?? TakeIn(image, result.Log ?? $"{report.Stem}/{result.Id}.log")).ToList();
        SendBack(result.Images.Except(now));
        report.Change(result, answer, now);
    }

    private void Discard(Result old, IEnumerable<string> images, string? newLog)
    {
        if (old.Log is { } log && log != newLog)
            File.Delete(Path.Combine(report.Folder, log));
        SendBack(images);
    }

    /// <summary>Moves an image beside the report, named for the log it goes with.</summary>
    /// <param name="image">Its path.</param>
    /// <param name="log">The log.</param>
    private string TakeIn(string image, string log)
    {
        var name = Path.ChangeExtension(log, null);
        var taken = Directory.GetFiles(Path.Combine(report.Folder, report.Stem)).Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var number = 1;
        while (taken.Contains($"{Path.GetFileName(name)}-{number}"))
            number++;
        var place = $"{name}-{number}{ExtensionOf(Path.GetFileName(image))}";
        File.Move(image, Path.Combine(report.Folder, place));
        origins[place] = image;
        return place;
    }

    /// <summary>Moves images back where they came from, unless that was before a resume or their place is taken.</summary>
    /// <param name="images">The images, relative to the report's folder.</param>
    private void SendBack(IEnumerable<string> images)
    {
        foreach (var image in images)
        {
            var at = Path.Combine(report.Folder, image);
            if (!origins.TryGetValue(image, out var from))
                tell($"{at} stays beside the report");
            else if (!TryMove(at, from))
                tell($"{from} stays at {at}");
        }
    }

    private async Task<string> SaveLogAsync(Question question, string at, CancellationToken ct)
    {
        var log = LogOf(question.Entry);
        var (read, logs) = await testbed.LogsAsync(question.ShownAt, at, ct);
        await File.WriteAllTextAsync(
            Path.Combine(report.Folder, log),
            $"{question.Commands}$ scripts/testbed.sh logs {question.ShownAt} {at}\n{logs}{(read ? "" : "(the testbed's logs could not be read)\n")}",
            ct);
        return log;
    }

    private string LogOf(Entry entry)
    {
        if (!Checks.IsAnythingElse(entry.Check.Id))
            return $"{report.Stem}/{entry.Check.Id}.log";
        var number = 1;
        while (File.Exists(Path.Combine(report.Folder, Name())))
            number++;
        return Name();

        string Name() => $"{report.Stem}/{entry.Check.Id}-{number}.log";
    }

    private async Task<JsonObject?> StatusAsync(CancellationToken ct)
    {
        var status = await testbed.StatusAsync(ct);
        if (status is null)
            tell("the testbed's status could not be read; recorded without its knobs and build");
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
}
