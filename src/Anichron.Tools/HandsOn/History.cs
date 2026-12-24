namespace Anichron.Tools.HandsOn;

/// <summary>The latest answer to each check in a device's finished reports.</summary>
internal sealed class History
{
    private readonly Dictionary<string, Result> latest = [];

    /// <summary>Takes the finished ones of <paramref name="reports"/>, the latest answer of each check by when it was given.</summary>
    /// <param name="reports">A device's reports, oldest first, which decides between answers given at one time.</param>
    public History(IEnumerable<RunReport> reports)
    {
        foreach (var result in reports.Where(report => report.IsFinished).SelectMany(report => report.Results).OrderBy(result => result.AnsweredAt, StringComparer.Ordinal))
            latest[result.Id] = result;
    }

    public Result? Latest(string checkId) => latest.GetValueOrDefault(checkId);
}

/// <summary>Which of a device's checks a run asks.</summary>
/// <param name="Name">Its name in a report.</param>
/// <param name="Label">What the menu calls it.</param>
/// <param name="Asks">Whether it asks a check, given the device's history.</param>
internal sealed record Scope(string Name, string Label, Func<Check, History, bool> Asks)
{
    public static IReadOnlyList<Scope> All => [
        new("blocking", "blocking checks only", (check, _) => check.Blocking),
        new("all", "all checks", (_, _) => true),
        new(
            "since-last",
            "since the last report: issues, skips, new and rewritten checks",
            (check, history) => history.Latest(check.Id) is not { } last
                || last.Answer is AnswerKinds.Issue or AnswerKinds.Skip
                || last.Text != check.Text),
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
    public IReadOnlyList<Check> ChecksOf(Area area)
        => AreaIds?.Contains(area.Id) == false
            ? []
            : [.. area.Checks.Where(check => !check.NotCovered && check.Devices.Contains(DeviceId) && Scope.Asks(check, History))];

    /// <summary>How much of the run is answered.</summary>
    /// <param name="areas">Every area.</param>
    /// <param name="answered">The ids the run answered.</param>
    public string Progress(IReadOnlyList<Area> areas, IReadOnlySet<string> answered)
    {
        var checks = areas.SelectMany(ChecksOf).ToList();
        return $"{Scope.Label}: {checks.Count(check => answered.Contains(check.Id))} of {checks.Count} answered";
    }

    /// <summary>Each area's checks and its place in the run, an area without checks included.</summary>
    /// <param name="areas">Every area.</param>
    public IReadOnlyList<AreaPlan> Plan(IReadOnlyList<Area> areas)
    {
        var asked = areas.Select(area => (Area: area, Checks: ChecksOf(area))).ToList();
        var total = asked.Sum(entry => entry.Checks.Count);
        var areaCount = asked.Count(entry => entry.Checks.Count > 0);
        return
        [
            .. asked.Select((entry, i) => new AreaPlan(entry.Area, entry.Checks)
            {
                Number = asked.Take(i + 1).Count(other => other.Checks.Count > 0),
                AreaCount = areaCount,
                Before = asked.Take(i).Sum(other => other.Checks.Count),
                Total = total,
            }),
        ];
    }
}

/// <summary>One area's part of a run.</summary>
/// <param name="Area">The area.</param>
/// <param name="Checks">Its checks the run asks, in order.</param>
internal sealed record AreaPlan(Area Area, IReadOnlyList<Check> Checks)
{
    /// <summary>The area's number among those with checks.</summary>
    public required int Number { get; init; }

    /// <summary>How many areas have checks.</summary>
    public required int AreaCount { get; init; }

    /// <summary>How many checks the run asks before the area.</summary>
    public required int Before { get; init; }

    /// <summary>How many checks the run asks.</summary>
    public required int Total { get; init; }

    public string Heading => $"{Area.Name} (area {Number} of {AreaCount})";

    /// <summary>Where the check at <paramref name="position"/> stands in its area and in the run.</summary>
    /// <param name="position">Its index in <see cref="Checks"/>.</param>
    public string PlaceOf(int position) => $"{Area.Name} {position + 1}/{Checks.Count} · run {Before + position + 1}/{Total}";

    /// <summary>The first check from <paramref name="position"/> on without an answer, or the checks' count.</summary>
    /// <param name="position">Where to look from.</param>
    /// <param name="answered">The answered ids.</param>
    public int NextFrom(int position, IReadOnlySet<string> answered)
        => position + Checks.Skip(position).TakeWhile(check => answered.Contains(check.Id)).Count();

    /// <summary>The position of a check, or the checks' count when it is not among them.</summary>
    /// <param name="checkId">The check.</param>
    public int PositionOf(string checkId) => Checks.TakeWhile(check => check.Id != checkId).Count();
}
