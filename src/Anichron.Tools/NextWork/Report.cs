using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

internal enum Kind
{
    Idea = 0,
    Parent = 1,
    Grilling = 2,
    Noted = 3,
    Design = 4,
    Ready = 5,
    Human = 6,
}

/// <summary>The /next-work report: the open issues classified, ranked and rendered as markdown tables.</summary>
internal static partial class Report
{
    private const int lastRank = int.MaxValue;
    private const string whyHeader = "| # | Title | Labels | Why |";
    private static string[] Skipped => ["needs-info", "wontfix", "release-record"];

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
        var byNumber = issues.ToDictionary(
            issue => issue.Number,
            issue => Classify(issue, snapshot, inProgress.Contains(issue.Number), releases, orders));

        var urgent = issues.Where(issue => issue.Labels.Contains(LabelScripts.HighPriority))
            .SelectMany(issue => Leaves(byNumber[issue.Number], byNumber))
            .DistinctBy(item => item.Issue.Number)
            .Ranked(noneFirst: true);
        var taken = urgent.Select(item => item.Issue.Number).ToHashSet();
        var rest = issues
            .Select(issue => byNumber[issue.Number])
            .OfType<Classified>()
            .Where(item => !taken.Contains(item.Issue.Number) && Kept(item.Issue, filters))
            .ToList();
        var pools = new Pools(
            urgent,
            [.. rest.Where(item => item.ReleaseRank is not null)],
            [.. rest.Where(item => item.ReleaseRank is null)],
            rest);
        return string.Join('\n', Sections
            .Select(section => (Section: section, Items: section.Items(pools)))
            .Where(shown => Shows(shown.Section, shown.Items.Count, filters))
            .Select(shown => shown.Section.Print(shown.Items))) + "\n";
    }

    /// <summary>The report's sections in print order; a named one is what <c>--table</c> takes.</summary>
    public static IEnumerable<string> Names => Sections.Select(section => section.Name).OfType<string>();

    private static Section[] Sections => [
        new(null, Shown.WhenAny, pools => pools.Urgent, Table("## High priority", whyHeader, UrgentRow, int.MaxValue)),
        new("ready", Shown.WhenWanted, pools => Of(pools.Released, Kind.Ready), Table("## Ready to implement", whyHeader, Row, 10)),
        new("design", Shown.WhenWanted, pools => Of(pools.Released, Kind.Design), Table("## Needs a design (`/design-issue <n>`)", whyHeader, Row, 10)),
        new("grilling", Shown.WhenWanted, pools => Of(pools.Released, Kind.Grilling), Table("## Needs grilling with the maintainer", whyHeader, Row, 10)),
        new("human", Shown.WhenWanted, pools => Of(pools.Released, Kind.Human), Table("## Ready for the maintainer", whyHeader, Row, 10)),
        new(
            "no-release",
            Shown.WhenWantedAndAny,
            pools => [.. Of(pools.Unreleased, Kind.Ready), .. Of(pools.Unreleased, Kind.Design), .. Of(pools.Unreleased, Kind.Grilling), .. Of(pools.Unreleased, Kind.Human)],
            Table("## No release label", "| # | Title | State | Labels | Why |", StateRow, int.MaxValue)),
        new(
            "ideas",
            Shown.WhenWantedAndAny,
            pools => [.. pools.Rest.Where(item => item.Kind == Kind.Idea).OrderBy(item => item.Issue.Number)],
            Table("## Ideas", "| # | Title | Labels |", IdeaRow, 5)),
        new("noted", Shown.Always, pools => Of(pools.Rest, Kind.Noted), Noted),
    ];

    private static bool Shows(Section section, int count, Filters filters) => section.Shown switch
    {
        Shown.WhenAny => count > 0,
        Shown.WhenWanted => Wanted(filters, section.Name!),
        Shown.WhenWantedAndAny => Wanted(filters, section.Name!) && (filters.Tables.Count > 0 || count > 0),
        _ => true,
    };

    private static string Noted(List<Classified> noted)
        => noted.Count == 0
            ? "**Also noted:** none."
            : "**Also noted:**\n\n" + string.Join('\n', noted.Select(item => $"- #{item.Issue.Number} {item.Issue.Title}: {item.Reason}"));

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
        bool inProgress,
        List<(int, int, int)> releases,
        Dictionary<string, List<int>> orders)
    {
        var state = issue.Labels.Where(snapshot.StateLabels.Contains).ToList();
        var verdict = Verdict(issue, snapshot, inProgress, state);
        if (verdict is not { } found)
            return null;
        var (kind, reason) = found;
        var release = issue.Labels.Min(ReleaseKey.Of);
        var order = issue.Milestone is { } milestone && orders.TryGetValue(milestone, out var list) && list.Contains(issue.Number)
            ? list.IndexOf(issue.Number) + 1
            : (int?)null;
        int? rank = release is { } key ? releases.IndexOf(key) + 1 : null;
        return new Classified(issue, kind, reason, rank, order, state);
    }

    private static (Kind Kind, string? Reason)? Verdict(
        OpenIssue issue, Snapshot snapshot, bool inProgress, List<string> state)
    {
        var labels = issue.Labels;
        var human = labels.Contains("ready-for-human");
        var ready = human || labels.Contains(LabelScripts.Ready);
        if (inProgress || labels.Any(label => Skipped.Contains(label) || label.StartsWith("wayfinder:", StringComparison.Ordinal)))
            return null;
        if (labels.Contains("idea"))
            return (Kind.Idea, "idea");
        if (issue.OpenChildren.Count > 0)
            return (Kind.Parent, null);
        if (!ready && IssueThread.OpenQuestions(issue.Comments))
            return (Kind.Grilling, "open questions unanswered");
        if (!ready && IssueThread.OpenObjection(issue.Comments))
            return (Kind.Grilling, "open objection");
        if (state.Contains("needs-triage"))
            return (Kind.Grilling, "needs-triage");
        if (state.Count == 0)
            return (Kind.Noted, "no state label");
        if (state.Count > 1)
            return (Kind.Noted, $"state labels {string.Join(", ", state)}");
        if (labels.Contains("needs-design"))
            return Design(issue);
        if (ready)
        {
            if (!snapshot.PassReadiness.Contains(issue.Number))
                return (Kind.Noted, "fails readiness");
            if (issue.BlockedBy > 0)
                return (Kind.Noted, $"blocked by {issue.BlockedBy}");
            return (human ? Kind.Human : Kind.Ready, "ready");
        }

        return null;
    }

    private static (Kind Kind, string? Reason) Design(OpenIssue issue)
    {
        var note = IssueThread.Note(issue.Comments);
        if (note is { ApprovedAfter: true })
            return (Kind.Noted, "note approved, still needs-design");
        if (issue.BlockedBy > 0)
            return (Kind.Noted, $"blocked by {issue.BlockedBy}, needs a design");
        return (Kind.Design, note switch
        {
            null => "needs-design, no note",
            { DecidedAfter: true } => "note awaits revision to its decision",
            _ => "note awaits review",
        });
    }

    private static IEnumerable<Classified> Leaves(Classified? item, Dictionary<int, Classified?> byNumber)
        => item switch
        {
            null => [],
            { Kind: Kind.Parent } => item.Issue.OpenChildren
                .SelectMany(child => byNumber.TryGetValue(child, out var found) ? Leaves(found, byNumber) : []),
            _ => [item],
        };

    private static bool Kept(OpenIssue issue, Filters filters)
        => (filters.Releases.Count == 0 || issue.Labels.Any(filters.Releases.Contains))
            && (filters.Milestones.Count == 0 || (issue.Milestone is { } milestone && filters.Milestones.Contains(milestone)));

    private static bool Wanted(Filters filters, string table) => filters.Tables.Count == 0 || filters.Tables.Contains(table);

    private static List<Classified> Of(List<Classified> items, Kind kind)
        => items.Where(item => item.Kind == kind).Ranked(noneFirst: false);

    private static List<Classified> Ranked(this IEnumerable<Classified> items, bool noneFirst)
        => [.. items
            .OrderBy(item => item.ReleaseRank ?? (noneFirst ? 0 : lastRank))
            .ThenBy(item => item.Order ?? lastRank)
            .ThenByDescending(item => item.Issue.Blocking)
            .ThenBy(item => item.Issue.Number)];

    private static Func<List<Classified>, string> Table(string heading, string header, Func<Classified, string> row, int limit)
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

    private static string Row(Classified item)
        => $"| #{item.Issue.Number} | {Cell(item.Issue.Title)} | {Cell(ShownLabels(item))} | {Cell(Evidence(item))} |";

    private static string StateRow(Classified item)
        => $"| #{item.Issue.Number} | {Cell(item.Issue.Title)} | {item.Kind} | {Cell(ShownLabels(item))} | {Cell(Evidence(item))} |";

    private static string IdeaRow(Classified item) => $"| #{item.Issue.Number} | {Cell(item.Issue.Title)} | {Cell(ShownLabels(item))} |";

    private static string UrgentRow(Classified item) => item.Kind switch
    {
        Kind.Noted => $"| #{item.Issue.Number} | {Cell(item.Issue.Title)} | {Cell(ShownLabels(item))} | {Cell("also noted: " + item.Reason)} |",
        _ => Row(item),
    };

    private static string Evidence(Classified item)
    {
        var parts = new List<string?>
        {
            item.Reason,
            (item.Issue.Milestone, item.Order) switch
            {
                (null, _) => "no milestone",
                (var milestone, null) => $"{milestone}, not in its order",
                var (milestone, order) => $"{milestone}, order {order}",
            },
        };
        if (item.Issue.Blocking > 0)
            parts.Add($"blocks {item.Issue.Blocking}");
        if (item.Issue.Parent is { } parent)
            parts.Add($"child of #{parent}");
        return string.Join("; ", parts);
    }

    private static string ShownLabels(Classified item) => string.Join(", ", item.Issue.Labels.Except(item.State));

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    [GeneratedRegex("#([0-9]+)")]
    private static partial Regex IssueReference();

    [GeneratedRegex("[^|]")]
    private static partial Regex NotPipe();

    private enum Shown
    {
        Always = 0,
        WhenAny = 1,
        WhenWanted = 2,
        WhenWantedAndAny = 3,
    }

    private sealed record Pools(List<Classified> Urgent, List<Classified> Released, List<Classified> Unreleased, List<Classified> Rest);

    private sealed record Section(string? Name, Shown Shown, Func<Pools, List<Classified>> Items, Func<List<Classified>, string> Print);

    private sealed record Classified(
        OpenIssue Issue, Kind Kind, string? Reason, int? ReleaseRank, int? Order, IReadOnlyList<string> State);
}
