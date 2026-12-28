using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>An issue's one status, in the order the report prints them.</summary>
internal enum Status
{
    Ready = 0,
    Design = 1,
    Grilling = 2,
    Human = 3,
    InProgress = 4,
    Blocked = 5,
    Info = 6,
    Relabel = 7,
    Parent = 8,
    Idea = 9,
}

/// <summary>The /next-work report: the open issues, each with one status, ranked and rendered as markdown tables.</summary>
internal static partial class Report
{
    private const int lastRank = int.MaxValue;
    private const string whyHeader = "| # | Title | Labels | Why |";
    private const string statusHeader = "| # | Title | Status | Labels | Why |";
    private const string idea = "idea";

    private static string[] Skipped => ["wontfix", "release-record"];

    public static string Render(Snapshot snapshot, Filters filters)
    {
        var issues = snapshot.Issues.Where(issue => !IsRenovateDashboard(issue)).ToList();
        var inProgress = Work.InProgress(snapshot);
        var releases = issues.SelectMany(issue => issue.Labels).Select(ReleaseKey.Of).OfType<(int, int, int)>()
            .Distinct().Order().ToList();
        var open = issues.Select(issue => issue.Number).ToHashSet();
        var orders = snapshot.Milestones.ToDictionary(
            milestone => milestone.Title,
            milestone => OrderedIssues(milestone.Description).Where(open.Contains).Distinct().ToList());
        var blocking = issues.SelectMany(issue => issue.BlockedBy.Select(blocker => (Blocker: blocker, issue.Number)))
            .ToLookup(link => link.Blocker, link => link.Number);
        var byNumber = issues
            .Select(issue => Classify(issue, snapshot, [.. inProgress[issue.Number]], [.. blocking[issue.Number]], releases, orders))
            .OfType<Classified>()
            .ToDictionary(item => item.Issue.Number);

        var urgent = byNumber.Values.Where(item => item.Issue.Labels.Contains(LabelScripts.HighPriority))
            .SelectMany(item => WithDescendants(item, byNumber))
            .DistinctBy(item => item.Issue.Number)
            .Ranked(noneFirst: true);
        var urgentNumbers = urgent.Select(item => item.Issue.Number).ToHashSet();
        var rest = byNumber.Values.Where(item => !urgentNumbers.Contains(item.Issue.Number) && InMilestones(item.Issue, filters)).ToList();
        var pools = new Pools(
            [.. urgent.Where(item => item.Status != Status.InProgress)],
            [.. Of(byNumber.Values, Status.InProgress).OrderByDescending(item => urgentNumbers.Contains(item.Issue.Number))],
            [.. rest.Where(item => !LacksRelease(item) && InReleases(item.Issue, filters))],
            [.. rest.Where(LacksRelease)]);
        return string.Join('\n', Sections
            .Select(section => (Section: section, Items: section.Items(pools)))
            .Where(shown => Shows(shown.Section, shown.Items.Count, filters))
            .Select(shown => shown.Section.Print(shown.Items)));
    }

    /// <summary>The report's sections in print order; a named one is what <c>--table</c> takes.</summary>
    public static IEnumerable<string> Names => Sections.Select(section => section.Name).OfType<string>();

    private static Section[] Sections => [
        new(null, Shown.WhenAny, pools => pools.Urgent, Table("## High priority", statusHeader, StatusRow)),
        new("ready", Shown.WhenWanted, pools => Of(pools.Listed, Status.Ready), Table("## Ready to implement", whyHeader, Row)),
        new("design", Shown.WhenWanted, pools => Of(pools.Listed, Status.Design), Table("## Needs a design (`/design-issue <n>`)", whyHeader, Row)),
        new("grilling", Shown.WhenWanted, pools => Of(pools.Listed, Status.Grilling), Table("## Needs grilling with the maintainer", whyHeader, Row)),
        new("human", Shown.WhenWanted, pools => Of(pools.Listed, Status.Human), Table("## Ready for the maintainer", whyHeader, Row)),
        new("in-progress", Shown.WhenWanted, pools => pools.InProgress, Table("## In progress", whyHeader, Row)),
        new("blocked", Shown.WhenWanted, pools => Of(pools.Listed, Status.Blocked), Table("## Blocked", "| # | Title | Blocked by | Labels | Why |", BlockedRow)),
        new("needs-info", Shown.WhenWantedAndAny, pools => Of(pools.Listed, Status.Info), Table("## Needs info", whyHeader, Row)),
        new("relabel", Shown.WhenWantedAndAny, pools => Of(pools.Listed, Status.Relabel), Table("## Needs relabelling", whyHeader, Row)),
        new("parents", Shown.WhenWantedAndAny, pools => Of(pools.Listed, Status.Parent), Table("## Parents", whyHeader, Row)),
        new(
            "ideas",
            Shown.WhenWantedAndAny,
            pools => [.. pools.Listed.Where(item => item.Status == Status.Idea).OrderBy(item => item.Issue.Number)],
            Table("## Ideas", "| # | Title | Labels |", IdeaRow, 5)),
        new(
            "no-release",
            Shown.WhenWanted,
            pools => [.. Enum.GetValues<Status>().SelectMany(status => Of(pools.Unreleased, status))],
            Table("## No release label", statusHeader, StatusRow)),
    ];

    private static bool Shows(Section section, int count, Filters filters) => section.Shown switch
    {
        Shown.WhenAny => count > 0,
        Shown.WhenWanted => Wanted(filters, section.Name!),
        _ => Wanted(filters, section.Name!) && (filters.Tables.Count > 0 || count > 0),
    };

    private static bool IsRenovateDashboard(OpenIssue issue)
        => issue.Title == "Dependency Dashboard" && issue.Author?.Contains("renovate", StringComparison.OrdinalIgnoreCase) == true;

    private static List<int> OrderedIssues(ReadOnlySpan<char> description)
    {
        var numbers = new List<int>();
        foreach (var match in IssueReference().EnumerateMatches(description))
            numbers.Add(int.Parse(description.Slice(match.Index + 1, match.Length - 1), CultureInfo.InvariantCulture));
        return numbers;
    }

    private static Classified? Classify(
        OpenIssue issue,
        Snapshot snapshot,
        IReadOnlyList<string> inProgress,
        IReadOnlyList<int> blocking,
        List<(int, int, int)> releases,
        Dictionary<string, List<int>> orders)
    {
        if (issue.Labels.Any(label => Skipped.Contains(label) || label.StartsWith("wayfinder:", StringComparison.Ordinal)))
            return null;
        var state = issue.Labels.Where(snapshot.StateLabels.Contains).ToList();
        var (status, reason) = inProgress.Count > 0
            ? (Status.InProgress, string.Join(", ", inProgress))
            : Verdict(issue, snapshot, state);
        var release = issue.Labels.Min(ReleaseKey.Of);
        var order = issue.Milestone is { } milestone && orders.TryGetValue(milestone, out var list) && list.Contains(issue.Number)
            ? list.IndexOf(issue.Number) + 1
            : (int?)null;
        int? rank = release is { } key ? releases.IndexOf(key) + 1 : null;
        return new Classified(issue, status, reason, blocking, rank, order);
    }

    private static (Status Status, string Reason) Verdict(OpenIssue issue, Snapshot snapshot, List<string> state)
    {
        var labels = issue.Labels;
        var human = labels.Contains(LabelScripts.Human);
        var ready = human || labels.Contains(LabelScripts.Ready);
        if (labels.Contains(idea))
            return (Status.Idea, idea);
        if (issue.OpenChildren.Count > 0)
            return (Status.Parent, $"open sub-issues {Numbers(issue.OpenChildren)}");
        if (state.Count > 1)
            return (Status.Relabel, $"state labels {string.Join(", ", state)}");
        if (labels.Contains(LabelScripts.Info))
            return (Status.Info, LabelScripts.Info);
        if (!ready && IssueThread.OpenQuestions(issue.Comments))
            return (Status.Grilling, "open questions unanswered");
        if (!ready && IssueThread.OpenObjection(issue.Comments))
            return (Status.Grilling, "open objection");
        if (state.Contains(LabelScripts.Triage))
            return (Status.Grilling, LabelScripts.Triage);
        if (state.Count == 0)
            return (Status.Relabel, "no state label");
        if (labels.Contains(LabelScripts.Design))
            return Design(issue);
        if (!ready)
            return (Status.Relabel, $"unknown state label {state[0]}");
        if (!snapshot.PassReadiness.Contains(issue.Number))
            return (Status.Relabel, "fails readiness");
        if (issue.BlockedBy.Count > 0)
            return (Status.Blocked, "otherwise ready");
        return (human ? Status.Human : Status.Ready, "ready");
    }

    private static (Status Status, string Reason) Design(OpenIssue issue)
    {
        var note = IssueThread.Note(issue.Comments);
        if (note is { ApprovedAfter: true })
            return (Status.Relabel, "note approved, still needs-design");
        if (issue.BlockedBy.Count > 0)
            return (Status.Blocked, "needs a design");
        return (Status.Design, note switch
        {
            null => "needs-design, no note",
            { DecidedAfter: true } => "note awaits revision to its decision",
            _ => "note awaits review",
        });
    }

    /// <summary>The issue and, when its status is parent, the same for each of its sub-issues.</summary>
    /// <param name="item">The issue.</param>
    /// <param name="byNumber">The issues the report covers.</param>
    private static IEnumerable<Classified> WithDescendants(Classified item, Dictionary<int, Classified> byNumber)
        => item.Status == Status.Parent
            ? [item, .. item.Issue.OpenChildren.SelectMany(child => byNumber.TryGetValue(child, out var found) ? WithDescendants(found, byNumber) : [])]
            : [item];

    private static bool LacksRelease(Classified item) => item.ReleaseRank is null && !item.Issue.Labels.Contains(idea);

    private static bool InReleases(OpenIssue issue, Filters filters)
        => filters.Releases.Count == 0 || issue.Labels.Any(filters.Releases.Contains);

    private static bool InMilestones(OpenIssue issue, Filters filters)
        => filters.Milestones.Count == 0 || (issue.Milestone is { } milestone && filters.Milestones.Contains(milestone));

    private static bool Wanted(Filters filters, string table) => filters.Tables.Count == 0 || filters.Tables.Contains(table);

    private static List<Classified> Of(IEnumerable<Classified> items, Status status)
        => items.Where(item => item.Status == status).Ranked(noneFirst: false);

    private static List<Classified> Ranked(this IEnumerable<Classified> items, bool noneFirst)
        => [.. items
            .OrderBy(item => item.ReleaseRank ?? (noneFirst ? 0 : lastRank))
            .ThenBy(item => item.Order ?? lastRank)
            .ThenByDescending(item => item.Blocking.Count)
            .ThenBy(item => item.Issue.Number)];

    private static Func<List<Classified>, string> Table(
        string heading, string header, Func<Classified, string> row, int limit = int.MaxValue)
        => items => Table(heading, header, items, row, limit);

    private static string Table(string heading, string header, List<Classified> items, Func<Classified, string> row, int limit)
    {
        if (items.Count == 0)
            return $"{heading}\n\nNone.\n";
        var table = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"{heading}\n\n{header}\n{NotPipe().Replace(header, "-")}\n")
            .AppendJoin('\n', items.Take(limit).Select(row))
            .Append("\n\n");
        if (items.Count > limit)
            return table.Append(CultureInfo.InvariantCulture, $"{limit} of {items.Count} shown.\n").ToString();
        return table.Append(CultureInfo.InvariantCulture, $"{items.Count} issue{(items.Count == 1 ? "" : "s")}.\n").ToString();
    }

    private static string Row(Classified item) => Cells(item, ShownLabels(item), Why(item));

    private static string StatusRow(Classified item) => Cells(item, StatusName(item.Status), ShownLabels(item), Why(item));

    private static string BlockedRow(Classified item)
        => Cells(item, Numbers(item.Issue.BlockedBy), ShownLabels(item), string.Join("; ", Evidence(item)));

    private static string IdeaRow(Classified item) => Cells(item, ShownLabels(item));

    private static string Cells(Classified item, params string[] rest)
        => $"| #{item.Issue.Number} | {string.Join(" | ", rest.Prepend(item.Issue.Title).Select(Cell))} |";

    private static string StatusName(Status status) => status switch
    {
        Status.Ready => "Ready",
        Status.Design => "Needs design",
        Status.Grilling => "Needs grilling",
        Status.Human => "Ready for maintainer",
        Status.InProgress => "In progress",
        Status.Blocked => "Blocked",
        Status.Info => "Needs info",
        Status.Relabel => "Needs relabelling",
        Status.Parent => "Parent",
        _ => "Idea",
    };

    private static string Why(Classified item)
    {
        var evidence = Evidence(item);
        if (item.Issue.BlockedBy.Count > 0)
            evidence.Add($"blocked by {Numbers(item.Issue.BlockedBy)}");
        return string.Join("; ", evidence);
    }

    private static List<string> Evidence(Classified item)
    {
        var parts = new List<string>
        {
            item.Reason,
            (item.Issue.Milestone, item.Order) switch
            {
                (null, _) => "no milestone",
                (var milestone, null) => $"{milestone}, not in its order",
                var (milestone, order) => $"{milestone}, order {order}",
            },
        };
        if (item.Blocking.Count > 0)
            parts.Add($"blocks {Numbers(item.Blocking)}");
        if (item.Issue.Parent is { } parent)
            parts.Add($"child of #{parent}");
        return parts;
    }

    private static string Numbers(IEnumerable<int> issues) => string.Join(", ", issues.Order().Select(number => $"#{number}"));

    /// <summary>The issue's labels but the state label its status already says.</summary>
    /// <param name="item">The issue.</param>
    private static string ShownLabels(Classified item) => string.Join(", ", item.Issue.Labels.Where(label => label != SaidBy(item.Status)));

    private static string? SaidBy(Status status) => status switch
    {
        Status.Ready => LabelScripts.Ready,
        Status.Design => LabelScripts.Design,
        Status.Grilling => LabelScripts.Triage,
        Status.Human => LabelScripts.Human,
        Status.Info => LabelScripts.Info,
        _ => null,
    };

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    [GeneratedRegex("#([0-9]+)")]
    private static partial Regex IssueReference();

    [GeneratedRegex("[^|]")]
    private static partial Regex NotPipe();

    private enum Shown
    {
        WhenAny = 0,
        WhenWanted = 1,
        WhenWantedAndAny = 2,
    }

    private sealed record Pools(
        List<Classified> Urgent, List<Classified> InProgress, List<Classified> Listed, List<Classified> Unreleased);

    private sealed record Section(string? Name, Shown Shown, Func<Pools, List<Classified>> Items, Func<List<Classified>, string> Print);

    private sealed record Classified(
        OpenIssue Issue, Status Status, string Reason, IReadOnlyList<int> Blocking, int? ReleaseRank, int? Order);
}
