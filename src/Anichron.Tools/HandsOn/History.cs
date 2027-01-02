namespace Anichron.Tools.HandsOn;

/// <summary>What a device's finished reports say of a check.</summary>
internal enum CheckState
{
    /// <summary>It was answered ok, or its answer was dropped, and it is not outdated.</summary>
    Passed = 0,

    /// <summary>It was never answered, or skipped.</summary>
    Unanswered = 1,

    /// <summary>A finding that was not dropped.</summary>
    Finding = 2,

    /// <summary>It passed, but it or what it looks at changed since, or that can't be told.</summary>
    Outdated = 3,
}

/// <summary>The latest answer to each check in a device's finished reports, and what it still says.</summary>
internal sealed class History
{
    private readonly Dictionary<string, Answered> latest;
    private readonly Dictionary<string, Checklist?> builds;

    private History(Dictionary<string, Answered> latest, Dictionary<string, Checklist?> builds) => (this.latest, this.builds) = (latest, builds);

    /// <summary>
    /// Takes the finished ones of <paramref name="reports"/>, the latest answer of each check by when it was given. A finding
    /// skipped when it was asked again answers nothing, unless it was dropped there; one still there is settled once the finding
    /// it verifies is dropped.
    /// </summary>
    /// <param name="reports">A device's reports, oldest first, which decides between answers given at one time.</param>
    /// <param name="archive">The checks each build had.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<History> ReadAsync(IEnumerable<RunReport> reports, CheckArchive archive, CancellationToken ct)
    {
        var all = reports.ToList();
        var dropped = all.SelectMany(report => report.Results)
            .Where(result => result.Dropped is not null)
            .Select(result => (result.Id, result.AnsweredAt))
            .ToHashSet();
        var latest = all.Where(report => report.IsFinished)
            .SelectMany(report => report.Results.Select(result => new Answered(result, TestbedBuild.RevisionsOf(report.BuildOf(result)))
            {
                IsDropped = result.Dropped is not null || (result.Verifies is { } verified && dropped.Contains((result.Id, verified))),
            }))
            .Where(answer => answer.Result.Verifies is null || answer.Result.Answer != AnswerKinds.Skip || answer.Result.Dropped is not null)
            .OrderBy(answer => answer.Result.AnsweredAt, StringComparer.Ordinal)
            .GroupBy(answer => answer.Result.Id)
            .ToDictionary(check => check.Key, check => check.Last());
        var builds = new Dictionary<string, Checklist?>();
        foreach (var revision in latest.Values.Where(answer => answer.IsSettled).SelectMany(answer => answer.Revisions).OfType<string>().Distinct())
            builds[revision] = (await archive.AtAsync(revision, ct))?.Checklist;
        return new History(latest, builds);
    }

    /// <summary>What the latest answer to a check says of it.</summary>
    /// <param name="check">The check as it is judged now.</param>
    public CheckState StateOf(Check check) => latest.GetValueOrDefault(check.Id) switch
    {
        null => CheckState.Unanswered,
        { IsSettled: true } last => IsOutdated(last, check) ? CheckState.Outdated : CheckState.Passed,
        { Result.IsFinding: true } => CheckState.Finding,
        _ => CheckState.Unanswered,
    };

    private bool IsOutdated(Answered last, Check check)
        => last.Result.Do != check.Do
            || last.Result.See != check.See
            || last.Result.Needs != check.Needs
            || last.Revisions.Any(revision => revision is null || builds[revision]?.Find(check.Id)?.Refs.ToHashSet().SetEquals(check.Refs) != true);

    /// <summary>An answer and what it was given on.</summary>
    /// <param name="Result">The answer.</param>
    /// <param name="Revisions">The commits of the API and the Worker; <c>null</c> for one that is not known.</param>
    private sealed record Answered(Result Result, IReadOnlyList<string?> Revisions)
    {
        /// <summary>Whether it, or the finding it verifies, was dropped.</summary>
        public required bool IsDropped { get; init; }

        /// <summary>Whether it leaves nothing to do, until its check or what that looks at changes.</summary>
        public bool IsSettled => Result.Answer == AnswerKinds.Ok || IsDropped;
    }
}

/// <summary>Which of a device's checks a run asks.</summary>
/// <param name="Name">Its name in a report.</param>
/// <param name="Label">What the menu calls it.</param>
/// <param name="Asks">Whether it asks a check, given the device's history.</param>
internal sealed record Scope(string Name, string Label, Func<Check, History, bool> Asks)
{
    /// <summary>The scope that asks every check.</summary>
    public static Scope Every => new("all", "all checks", (_, _) => true);

    public static IReadOnlyList<Scope> All => [
        new("blocking", "blocking checks only", (check, _) => check.Blocking),
        Every,
        new(
            "since-last",
            "since the last report: findings, skips, new and outdated checks",
            (check, history) => history.StateOf(check) != CheckState.Passed),
    ];

    public static Scope? Named(string? name) => All.FirstOrDefault(scope => scope.Name == name);
}

/// <summary>What a run asks: the checks of its areas that name its device and are in its scope.</summary>
/// <param name="DeviceId">The device.</param>
/// <param name="Scope">The scope.</param>
/// <param name="AreaIds">The picked areas; <c>null</c> for every area.</param>
/// <param name="History">The device's history.</param>
internal sealed record Selection(string DeviceId, Scope Scope, IEnumerable<string>? AreaIds, History History)
{
    /// <summary>The ids of the only checks it asks; <c>null</c> for no such limit.</summary>
    public IEnumerable<string>? CheckIds { get; init; }

    public IReadOnlyList<Check> ChecksOf(Area area)
        => AreaIds?.Contains(area.Id) == false
            ? []
            : [.. area.Checks.Where(check => check.IsAskedOn(DeviceId) && CheckIds?.Contains(check.Id) != false && Scope.Asks(check, History))];

    /// <summary>How much of the run is answered.</summary>
    /// <param name="areas">Every area.</param>
    /// <param name="answered">The ids the run answered.</param>
    public string Progress(IReadOnlyList<Area> areas, IReadOnlySet<string> answered)
    {
        var checks = areas.SelectMany(ChecksOf).ToList();
        return $"{Scope.Label}: {checks.Count(check => answered.Contains(check.Id))} of {checks.Count} answered";
    }

    /// <summary>The run's legs.</summary>
    /// <param name="checklist">Every area and condition.</param>
    public IReadOnlyList<Leg> Plan(Checklist checklist) => Leg.Plan(checklist, ChecksOf);
}

/// <summary>One area's part of a run: its checks that need no condition, or those that need one.</summary>
/// <param name="Area">The area.</param>
/// <param name="Condition">What the device is set to; <c>null</c> for the area's own start.</param>
/// <param name="Checks">Its checks the run asks, in order.</param>
internal sealed record Leg(Area Area, Condition? Condition, IReadOnlyList<Check> Checks)
{
    /// <summary>The area's number among those with checks under the same condition.</summary>
    public int Number { get; init; }

    /// <summary>How many areas have checks under the same condition.</summary>
    public int AreaCount { get; init; }

    /// <summary>How many checks the run asks before the leg.</summary>
    public int Before { get; init; }

    /// <summary>How many checks the run asks.</summary>
    public int Total { get; init; }

    /// <summary>
    /// The legs of a run, in order: every area's checks that need no condition, an area without such checks included, then
    /// for each condition the areas with checks that need it.
    /// </summary>
    /// <param name="checklist">Every area and condition.</param>
    /// <param name="checksOf">The checks the run asks of an area.</param>
    public static IReadOnlyList<Leg> Plan(Checklist checklist, Func<Area, IReadOnlyList<Check>> checksOf)
    {
        List<Leg> legs =
        [
            .. checklist.Areas.Select(area => LegOf(area, null)),
            .. checklist.Conditions.SelectMany(condition => checklist.Areas.Select(area => LegOf(area, condition))).Where(leg => leg.Checks.Count > 0),
        ];
        var total = legs.Sum(leg => leg.Checks.Count);
        return
        [
            .. legs.Select((leg, i) => leg with
            {
                Number = legs.Take(i + 1).Count(other => IsBeside(other, leg)),
                AreaCount = legs.Count(other => IsBeside(other, leg)),
                Before = legs.Take(i).Sum(other => other.Checks.Count),
                Total = total,
            }),
        ];

        Leg LegOf(Area area, Condition? condition) => new(area, condition, [.. checksOf(area).Where(check => check.Needs == condition?.Id)]);
    }

    private static bool IsBeside(Leg other, Leg leg) => other.Condition == leg.Condition && other.Checks.Count > 0;

    /// <summary>Whether this is the area's own part of a run, whose end is the area's end. One that asks findings again has none.</summary>
    public bool IsOwnStart => Condition is null && Checks.All(check => check.Verifies is null);

    public string Name => Condition is null ? Area.Name : $"{Condition.Name}, {Area.Name}";

    public string Heading => $"{Name} (area {Number} of {AreaCount})";

    /// <summary>Where the check at <paramref name="position"/> stands in its leg and in the run.</summary>
    /// <param name="position">Its index in <see cref="Checks"/>.</param>
    public string PlaceOf(int position) => $"{Name} {position + 1}/{Checks.Count} · run {Before + position + 1}/{Total}";

    /// <summary>The step of a check; for one the area no longer has, a step of its own.</summary>
    /// <param name="check">The check.</param>
    public Step StepOf(Check check) => Area.Steps.FirstOrDefault(step => step.Checks.Contains(check)) ?? new Step(check.Do);

    /// <summary>The testbed cases a step and its checks in this leg name.</summary>
    /// <param name="step">The step.</param>
    public IReadOnlyList<string> CasesOf(Step step) => [.. ChecksOf(step).SelectMany(check => check.Cases).Distinct()];

    /// <summary>The checks of a step that this leg asks.</summary>
    /// <param name="step">The step.</param>
    public IEnumerable<Check> ChecksOf(Step step) => step.Checks.Where(Checks.Contains);

    /// <summary>The position of the first check without an answer, or the checks' count.</summary>
    /// <param name="answered">The answered checks' keys.</param>
    public int FirstWithout(IReadOnlySet<string> answered) => Checks.TakeWhile(check => answered.Contains(check.Key)).Count();

    /// <summary>The position of a check, or the checks' count when it is not among them.</summary>
    /// <param name="key">The check's key.</param>
    public int PositionOf(string key) => Checks.TakeWhile(check => check.Key != key).Count();
}
