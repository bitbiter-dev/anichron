using Anichron.Tools.Terminal;
using System.Globalization;

namespace Anichron.Tools.HandsOn;

/// <summary>What a run shows, view by view, from its answers.</summary>
/// <param name="ink">Colours it.</param>
/// <param name="answers">The run's answers.</param>
internal sealed class Views(Ink ink, RunAnswers answers)
{
    private const int barLength = 20;

    /// <summary>A check: where it is, its step's action, the step's expectations with their answers, and its own answer.</summary>
    /// <param name="question">The check.</param>
    /// <param name="hasDetails">Whether its id, refs and its answer's files show.</param>
    /// <param name="isSetUp">Whether its leg is set up on the testbed.</param>
    public IReadOnlyList<Row> Check(Question question, bool hasDetails, bool isSetUp)
    {
        var (leg, check, _) = question.Entry;
        var isPlanned = question.Entry.IsPlanned;
        var step = leg.StepOf(check);
        return
        [
            new("", ink.Strong(isPlanned ? leg.PlaceOf(leg.PositionOf(check.Key)) : $"{leg.Name} · no longer asked")),
            Progress,
            Row.Blank,
            new("Do   ", step.Do),
            .. step.Command is { } command ? [new Row("     ", $"r runs: scripts/testbed.sh {string.Join(' ', command)}")] : Array.Empty<Row>(),
            Row.Blank,
            .. (isPlanned ? leg.ChecksOf(step) : [check]).Select((other, i) => Expectation(leg, other, i == 0 ? "See" : "", other == check)),
            .. check.Verifies is { } asked ? Found(asked) : [],
            .. Given(question.Entry),
            .. isSetUp ? Array.Empty<Row>() : [new Row("", ink.Warning($"{leg.Name} is not set up now, so the device may show something else."))],
            .. hasDetails ? Details(question.Entry) : [],
        ];
    }

    /// <summary>"Anything else?", or one of its answers.</summary>
    /// <param name="question">The question.</param>
    /// <param name="hasDetails">Whether its id and its answer's files show.</param>
    public IReadOnlyList<Row> AnythingElse(Question question, bool hasDetails)
    {
        return
        [
            new("", ink.Strong(question.Entry.Leg.Name)),
            Progress,
            Row.Blank,
            new("Tap around: ", question.Entry.Check.Do),
            new("", question.Entry.Check.See),
            .. Given(question.Entry),
            .. hasDetails ? Details(question.Entry) : [],
        ];
    }

    /// <summary>A leg's opening.</summary>
    /// <param name="leg">The leg.</param>
    public IReadOnlyList<Row> Opening(Leg leg)
        => [new("", ink.Strong(leg.Heading)), Progress, Row.Blank, new("", leg.Area.Summary), new("Start in: ", leg.Area.StartIn)];

    /// <summary>The start of a condition's pass.</summary>
    /// <param name="condition">The condition.</param>
    public IReadOnlyList<Row> Pass(Condition condition) => [new("", ink.Strong(condition.Name)), Progress, Row.Blank, new("", condition.Set)];

    /// <summary>The run's legs, each with how much is answered and its findings.</summary>
    public IReadOnlyList<Row> Overview()
    {
        return
        [
            new("", ink.Strong("Areas")),
            Progress,
            Row.Blank,
            .. answers.Sections.SelectMany((leg, i) => Section(leg, i + 1)),
        ];
    }

    /// <summary>A leg's checks and its answers to "Anything else?", numbered.</summary>
    /// <param name="leg">The leg.</param>
    public IReadOnlyList<Row> Entries(Leg leg)
    {
        return
        [
            new("", ink.Strong(leg.Name)),
            Row.Blank,
            .. answers.EntriesOf(leg).Select((entry, i) => new Row(
                Numbered(i + 1), $"{entry.Check.See}  {(entry.Result is { } result ? Said(result) : ink.Dim("not answered"))}")),
        ];
    }

    private Row Progress
    {
        get
        {
            var checks = answers.Sections.SelectMany(leg => leg.Checks).Select(check => check.Key).ToList();
            var left = checks.Except(answers.Report.AnsweredKeys).Count();
            var filled = (checks.Count - left) * barLength / Math.Max(1, checks.Count);
            var bar = new string('█', filled) + ink.Dim(new string('░', barLength - filled));
            return new Row($"{bar}  ", answers.Report.Counts + TimeLeft(left));
        }
    }

    /// <summary>The time the unanswered checks take at the run's own pace; nothing before one was shown and answered.</summary>
    /// <param name="unanswered">How many they are.</param>
    private string TimeLeft(int unanswered)
    {
        var paces = answers.Report.Results.Where(result => result.ShownAt is not null).Select(result => TimeOf(result.AnsweredAt!) - TimeOf(result.ShownAt!)).ToList();
        if (paces.Count == 0 || unanswered == 0)
            return "";
        var minutes = (int)Math.Ceiling(paces.Average(pace => pace.TotalMinutes) * unanswered);
        return minutes < 60 ? $" · about {minutes} min left" : $" · about {minutes / 60} h {minutes % 60} min left";
    }

    private static DateTimeOffset TimeOf(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private Row Expectation(Leg leg, Check check, string label, bool isCurrent)
    {
        var result = isCurrent ? null : answers.EntriesOf(leg)[leg.PositionOf(check.Key)].Result;
        var blocking = check.Blocking ? $"  {ink.Warning("blocking")}" : "";
        var answer = result is null ? "" : $"  {Kind(result)}";
        return new Row(label.PadRight(5) + (isCurrent ? "▸ " : "  "), check.See + blocking + answer);
    }

    private static IEnumerable<Row> Found(SortedFinding asked)
    {
        var finding = asked.Finding;
        yield return Row.Blank;
        yield return new Row("Found  ", finding.Line);
        yield return new Row("On     ", TestbedBuild.Named(finding.Build));
        foreach (var image in finding.Images)
            yield return new Row("Image  ", image);
        yield return new Row("Issue  ", IssueOf(asked));
    }

    private static string IssueOf(SortedFinding asked) => asked switch
    {
        { Issue: { } issue } => $"#{issue.Number}, {StateOf(issue.State)}: {issue.Title}",
        { Finding.Issue: { } number } => $"#{number}, state unknown",
        _ => "none recorded",
    };

    private static string StateOf(FindingIssueState state) => state switch
    {
        FindingIssueState.Open => "open",
        FindingIssueState.NotPlanned => "closed as not planned",
        _ => "closed",
    };

    private IEnumerable<Row> Given(Entry entry) => entry.Result is { } result ? [Row.Blank, new Row("Answered: ", Said(result))] : [];

    private IEnumerable<Row> Details(Entry entry)
    {
        yield return Row.Blank;
        yield return new Row("id: ", entry.Check.Id);
        if (entry.Check.Refs.Count > 0)
            yield return new Row("refs: ", string.Join(' ', entry.Check.Refs));
        if (entry.Result is null)
            yield break;
        var result = entry.Result;
        if (result.Log is { } log)
            yield return new Row("log: ", Path.Combine(answers.Report.Folder, log));
        foreach (var image in result.Images)
            yield return new Row("image: ", Path.Combine(answers.Report.Folder, image));
        yield return new Row("build: ", TestbedBuild.Named(result.Build));
    }

    private IEnumerable<Row> Section(Leg leg, int number)
    {
        var entries = answers.EntriesOf(leg);
        yield return new Row(Numbered(number), $"{leg.Name}  {entries.Count(entry => entry is { IsPlanned: true, Result: not null })} of {leg.Checks.Count}");
        foreach (var result in entries.Select(entry => entry.Result).OfType<Result>().Where(result => result.Answer == AnswerKinds.Finding))
            yield return new Row("     ", Said(result));
    }

    private static string Numbered(int number) => $"{number,3}  ";

    private string Kind(Result result)
    {
        var word = result.Verifies is null ? result.Answer! : AnswerKinds.Verifying(result.Answer!);
        return result.Answer switch
        {
            AnswerKinds.Ok => ink.Good(word),
            AnswerKinds.Finding => ink.Error(word),
            _ => ink.Dim(word),
        };
    }

    private string Said(Result result) => result switch
    {
        { Number: { } number } => $"{Kind(result)} {Result.NameOf(number)}: {result.Finding}",
        { SameAs: { } number } => $"{Kind(result)}, same as {Result.NameOf(number)}: {answers.Report.LineOf(result)}",
        { Reason: { } reason } => $"{Kind(result)}: {reason}",
        _ => Kind(result),
    };
}
