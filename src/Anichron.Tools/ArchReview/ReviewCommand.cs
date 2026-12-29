using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.ArchReview;

/// <summary>
/// The <c>arch-review</c> tool (<c>scripts/arch-review.sh</c>, whose header says what each command does): the
/// bookkeeping of an architecture review (<c>.claude/docs/design-process.md</c>, "Architecture review").
/// </summary>
/// <param name="git">The checkout.</param>
/// <param name="tracker">GitHub.</param>
/// <param name="clock">Dates a mark.</param>
/// <param name="output">Standard output.</param>
internal sealed partial class ReviewCommand(IReviewGit git, IReviewTracker tracker, TimeProvider clock, TextWriter output)
{
    private const string usage = "usage: scripts/arch-review.sh range | file [--blocks <issue>]... '#<issue> <words>'... | close <issue> <commit> <comment-file>";
    private const string master = "origin/master";
    private const int wholeCodebaseEvery = 5;

    public Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => arguments.ToArray() switch
        {
            ["range"] => RangeAsync(ct),
            ["file", .. var findings] => FileAsync(findings, ct),
            ["close", var issue, var commit, var comment] => CloseAsync(Number(issue), commit, comment, ct),
            _ => throw Usage(),
        };

    private async Task<int> RangeAsync(CancellationToken ct)
    {
        var marks = await FetchedMarksAsync(ct);
        var head = await ResolvedAsync(master, ct);
        var number = marks.Count + 1;
        var next = (number + wholeCodebaseEvery - 1) / wholeCodebaseEvery * wholeCodebaseEvery;
        await SayAsync($"range: {marks[^1].Commit}..{head} (since {marks[^1].Reference})", ct);
        await SayAsync(
            next == number
                ? $"review {Text(number)}: the whole-codebase pass is due"
                : $"review {Text(number)}: the whole-codebase pass is due in review {Text(next)}, or before a release tag",
            ct);
        return 0;
    }

    private async Task<int> FileAsync(string[] arguments, CancellationToken ct)
    {
        var (blocked, entries) = Findings(arguments);
        var findings = new List<Finding>();
        foreach (var entry in entries)
            findings.Add(Placed(entry, await tracker.IssueAsync(entry.Issue, ct)));
        foreach (var number in blocked)
            RefuseLater(Open(await tracker.IssueAsync(number, ct)), findings);
        var orders = new List<NewOrder>();
        foreach (var milestone in findings.Where(finding => finding.Order is not null).GroupBy(finding => finding.Order!.Milestone))
            orders.Add(await OrderAsync(milestone.Key, [.. milestone], ct));

        foreach (var urgent in findings.Where(finding => finding.Order is null))
            await SayAsync($"#{Text(urgent.Issue.Number)} is high-priority, so it needs no entry", ct);
        foreach (var order in orders)
            await DescribeAsync(order, ct);
        foreach (var number in blocked)
            await BlockAsync(number, [.. findings.Select(finding => finding.Issue)], ct);
        return 0;
    }

    private async Task<NewOrder> OrderAsync(ReviewMilestone milestone, IReadOnlyList<Finding> findings, CancellationToken ct)
    {
        var before = await tracker.DescriptionAsync(milestone.Number, ct);
        var after = before;
        foreach (var release in findings.GroupBy(finding => finding.Order!.Release))
        {
            after = MilestoneOrder.WithNext(after, release.Key, [.. release.Select(finding => finding.Entry)])
                ?? throw new ToolStopException($"the milestone {milestone.Title} has no line 'Order:', so nothing changed");
        }

        return new NewOrder(milestone, findings, after, after != before);
    }

    private async Task DescribeAsync(NewOrder order, CancellationToken ct)
    {
        if (order.Changes)
            await tracker.DescribeAsync(order.Milestone.Number, order.Description, ct);
        await SayAsync($"{Numbers(order.Filed.Select(finding => finding.Issue))} in the order of {order.Milestone.Title}", ct);
    }

    private async Task BlockAsync(int number, IReadOnlyList<ReviewIssue> blockers, CancellationToken ct)
    {
        var linked = await tracker.BlockersAsync(number, ct);
        foreach (var blocker in blockers.Where(blocker => !linked.Contains(blocker.Number)))
            await tracker.BlockAsync(number, blocker, ct);
        await SayAsync($"{Numbers(blockers)} blocking #{Text(number)}", ct);
    }

    private async Task<int> CloseAsync(int number, string revision, string commentFile, CancellationToken ct)
    {
        var comment = File.Exists(commentFile) ? (await File.ReadAllTextAsync(commentFile, ct)).Trim() : "";
        if (comment.Length == 0)
            throw new ToolStopException($"no comment in {commentFile}");
        if (!(await tracker.IssueAsync(number, ct)).IsOpen)
            throw new ToolStopException($"#{Text(number)} is closed already");

        var marks = await FetchedMarksAsync(ct);
        var commit = await ResolvedAsync(revision, ct);
        if (!await git.IsAncestorAsync(commit, master, ct))
            throw new ToolStopException($"{commit} is not on {master}");
        if (!await git.IsAncestorAsync(marks[^1].Commit, commit, ct))
            throw new ToolStopException($"{commit} is before the last review, {marks[^1].Reference}");

        if (marks[^1].Commit == commit)
            throw new ToolStopException($"{commit} is where the last review ended, {marks[^1].Reference}");

        var mark = ReviewMarks.Next(marks, commit, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        if (!await git.PushAsync(commit, mark.Reference, ct))
            throw new ToolStopException($"{mark.Reference} was not pushed (above), so #{Text(number)} stays open");
        var closing = $"Reviewed `{marks[^1].Reference["refs/".Length..]}..{commit[..8]}`, marked as `{mark.Reference}`. This is review {Text(marks.Count + 1)}.\n\n{comment}";
        try
        {
            await tracker.CloseAsync(number, closing, CancellationToken.None);
        }
        catch (GitHubException e)
        {
            throw new ToolStopException($"{e.Message}\nThe review is marked as {mark.Reference}, but #{Text(number)} may still be open; close it by hand with this comment:\n\n{closing}");
        }

        await SayAsync($"#{Text(number)} closed, the review marked as {mark.Reference}", ct);
        return 0;
    }

    private async Task<IReadOnlyList<ReviewMark>> FetchedMarksAsync(CancellationToken ct)
    {
        if (!await git.FetchMasterAsync(ct))
            throw new ToolStopException($"{master} was not fetched (above)");
        var marks = ReviewMarks.Of(await git.ReviewRefsAsync(ct));
        return marks.Count > 0 ? marks : throw new ToolStopException($"origin has no {ReviewMarks.Prefix}* ref; push one at the last reviewed commit");
    }

    private async Task<string> ResolvedAsync(string revision, CancellationToken ct)
        => await git.ResolveAsync(revision, ct) ?? throw new ToolStopException($"there is no commit {revision}");

    private static (IReadOnlyList<int> Blocked, IReadOnlyList<OrderEntry> Entries) Findings(string[] arguments)
    {
        var blocked = new List<int>();
        var rest = arguments;
        while (rest is ["--blocks", var issue, .. var after])
        {
            blocked.Add(Number(issue));
            rest = after;
        }

        var matches = rest.Select(argument => FindingArgument().Match(argument)).ToList();
        if (matches.Count == 0 || matches.Exists(match => !match.Success))
            throw Usage();
        var entries = matches.ConvertAll(match => new OrderEntry(Number(match.Groups["issue"].Value), match.Groups["words"].Value));
        return blocked.Concat(entries.Select(entry => entry.Issue)).GroupBy(issue => issue).FirstOrDefault(issue => issue.Skip(1).Any()) is { } twice
            ? throw new ToolStopException($"#{Text(twice.Key)} is given twice, so nothing changed")
            : (blocked, entries);
    }

    private static void RefuseLater(ReviewIssue blocked, IReadOnlyList<Finding> findings)
    {
        if (findings.FirstOrDefault(finding => finding.Issue.IsForALaterReleaseThan(blocked)) is { } later)
        {
            throw new ToolStopException(
                $"#{Text(later.Issue.Number)} is for a later release than #{Text(blocked.Number)}, so it can't block it and nothing changed; file it in a call of its own");
        }
    }

    private static Finding Placed(OrderEntry entry, ReviewIssue issue)
    {
        var number = Text(entry.Issue);
        if (Open(issue).Labels.Contains(LabelScripts.HighPriority))
            return new Finding(entry, issue, null);
        return new Finding(entry, issue, new Place(
            issue.Milestone ?? throw new ToolStopException($"#{number} has no milestone, so nothing changed"),
            issue.Release ?? throw new ToolStopException($"#{number} has no release label, so nothing changed")));
    }

    private static ReviewIssue Open(ReviewIssue issue)
        => issue.IsOpen ? issue : throw new ToolStopException($"#{Text(issue.Number)} is closed, so nothing changed");

    private static int Number(string argument)
        => int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : throw Usage();

    private static ToolStopException Usage() => new(usage, 2);

    private static string Numbers(IEnumerable<ReviewIssue> issues) => string.Join(", ", issues.Select(issue => $"#{Text(issue.Number)}"));

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private Task SayAsync(string line, CancellationToken ct) => output.WriteLineAsync(line.AsMemory(), ct);

    [GeneratedRegex(@"\A#(?<issue>[0-9]+) (?<words>\S.*)\z")]
    private static partial Regex FindingArgument();

    /// <summary>A filed finding.</summary>
    /// <param name="Entry">Its entry.</param>
    /// <param name="Issue">Its issue.</param>
    /// <param name="Order">Where its entry goes, or <c>null</c> when it needs none.</param>
    private sealed record Finding(OrderEntry Entry, ReviewIssue Issue, Place? Order);

    /// <summary>A group of a milestone's order.</summary>
    /// <param name="Milestone">The milestone.</param>
    /// <param name="Release">The release label.</param>
    private sealed record Place(ReviewMilestone Milestone, string Release);

    /// <summary>A milestone's order with the findings in it.</summary>
    /// <param name="Milestone">The milestone.</param>
    /// <param name="Filed">The findings.</param>
    /// <param name="Description">Its description then.</param>
    /// <param name="Changes">Whether that differs from the one it has.</param>
    private sealed record NewOrder(ReviewMilestone Milestone, IReadOnlyList<Finding> Filed, string Description, bool Changes);
}
