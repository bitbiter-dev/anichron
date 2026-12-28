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
        var marks = await MarksAsync(ct);
        var head = await CommitAsync(master, ct);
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

        foreach (var urgent in findings.Where(finding => finding.Order is null))
            await SayAsync($"#{Text(urgent.Issue.Number)} is high-priority, so it needs no entry", ct);
        foreach (var milestone in findings.Where(finding => finding.Order is not null).GroupBy(finding => finding.Order!.Milestone))
            await OrderAsync(milestone.Key, [.. milestone], ct);
        foreach (var number in blocked)
            await BlockAsync(number, [.. findings.Select(finding => finding.Issue)], ct);
        return 0;
    }

    private async Task OrderAsync(ReviewMilestone milestone, IReadOnlyList<Finding> findings, CancellationToken ct)
    {
        var before = await tracker.DescriptionAsync(milestone.Number, ct);
        var after = before;
        foreach (var release in findings.GroupBy(finding => finding.Order!.Release))
        {
            after = MilestoneOrder.WithNext(after, release.Key, [.. release.Select(finding => finding.Entry)])
                ?? throw new ToolStopException($"the milestone {milestone.Title} has no line 'Order:', so its order did not change");
        }

        if (after != before)
            await tracker.DescribeAsync(milestone.Number, after, ct);
        await SayAsync($"{Numbers(findings.Select(finding => finding.Issue))} in the order of {milestone.Title}", ct);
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

        var marks = await MarksAsync(ct);
        var commit = await CommitAsync(revision, ct);
        if (!await git.IsAncestorAsync(commit, master, ct))
            throw new ToolStopException($"{commit} is not on {master}");
        if (!await git.IsAncestorAsync(marks[^1].Commit, commit, ct))
            throw new ToolStopException($"{commit} is before the last review, {marks[^1].Reference}");

        if (marks[^1].Commit != commit)
        {
            var next = ReviewMarks.Next(marks, commit, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
            if (!await git.PushAsync(commit, next.Reference, ct))
                throw new ToolStopException($"{next.Reference} was not pushed (above), so #{Text(number)} stays open");
            marks = [.. marks, next];
        }
        else if (marks.Count == 1)
        {
            throw new ToolStopException($"{commit} is the first review's, so no review ends at it");
        }

        var (last, mark) = (marks[^2], marks[^1]);
        await tracker.CloseAsync(
            number, $"Reviewed `{last.Reference["refs/".Length..]}..{commit[..8]}`, marked as `{mark.Reference}`. This is review {Text(marks.Count)}.\n\n{comment}", ct);
        await SayAsync($"#{Text(number)} closed, the review marked as {mark.Reference}", ct);
        return 0;
    }

    private async Task<IReadOnlyList<ReviewMark>> MarksAsync(CancellationToken ct)
    {
        if (!await git.FetchMasterAsync(ct))
            throw new ToolStopException($"{master} was not fetched (above)");
        var marks = ReviewMarks.Of(await git.ReviewRefsAsync(ct));
        return marks.Count > 0 ? marks : throw new ToolStopException($"origin has no {ReviewMarks.Prefix}* ref; push one at the last reviewed commit");
    }

    private async Task<string> CommitAsync(string revision, CancellationToken ct)
        => await git.CommitAsync(revision, ct) ?? throw new ToolStopException($"there is no commit {revision}");

    private static (IReadOnlyList<int> Blocked, IReadOnlyList<OrderEntry> Entries) Findings(string[] arguments)
    {
        var blocked = new List<int>();
        var rest = arguments;
        while (rest is ["--blocks", var issue, .. var after])
        {
            blocked.Add(Number(issue));
            rest = after;
        }

        var entries = rest.Select(argument => FindingArgument().Match(argument)).ToList();
        return entries.Count > 0 && entries.TrueForAll(entry => entry.Success)
            ? (blocked, [.. entries.Select(entry => new OrderEntry(Number(entry.Groups["issue"].Value), entry.Groups["words"].Value))])
            : throw Usage();
    }

    private static Finding Placed(OrderEntry entry, ReviewIssue issue)
    {
        var number = Text(entry.Issue);
        if (!issue.IsOpen)
            throw new ToolStopException($"#{number} is closed, so nothing changed");
        if (issue.Labels.Contains("high-priority"))
            return new Finding(entry, issue, null);
        return new Finding(entry, issue, new Place(
            issue.Milestone ?? throw new ToolStopException($"#{number} has no milestone, so nothing changed"),
            issue.Labels.Where(label => ReleaseKey.Of(label) is not null).MinBy(ReleaseKey.Of)
                ?? throw new ToolStopException($"#{number} has no release label, so nothing changed")));
    }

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
}
