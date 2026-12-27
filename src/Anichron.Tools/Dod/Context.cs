using Anichron.Tools.Done;
using System.Text;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>
/// <c>scripts/dod.sh context &lt;pr&gt;</c>: everything the <c>dod-reviewer</c> decides from, in one print. It refuses
/// unless HEAD is the PR's head (<c>head mismatch: push first</c>).
/// </summary>
/// <remarks>
/// <para>
/// <c>mode: full</c> prints the PR (title, body), each comment with its link (another account's marked and quoted), each issue it closes (its body quoted) with its comments,
/// the changed paths, the rows to decide with why each triggered and its rule sections read at the head, the diff
/// (whole up to <see cref="DiffLines"/>, else only the files that triggered a row), and a draft <c>## Done</c>: the
/// author's rows, then each triggered row left out (claim —), with rulings and a current look applied.
/// </para>
/// <para>
/// <c>mode: delta</c>, when the body's <c>Reviewed at</c> sha is an ancestor of HEAD, prints the change since it as
/// <c>land.sh</c> counts it (<see cref="IDodGit.ChangesAfterAsync"/>). It decides again every row not DONE, every row
/// the change triggers and every row newly triggered, with those files' whole diffs; it carries every other row and
/// every ruled row, its evidence pinned once with <c>@&lt;sha7&gt;</c>. A change that edits the Definition of Done or
/// its trigger table makes it a full review.
/// </para>
/// </remarks>
/// <param name="git">The PR's worktree.</param>
/// <param name="gitHub">GitHub.</param>
/// <param name="output">Where the context goes.</param>
internal sealed partial class Context(IDodGit git, IDodGitHub gitHub, TextWriter output)
{
    /// <summary>Above this many lines, only the files that triggered a row to decide are printed.</summary>
    public const int DiffLines = 4000;

    private const int shownTriggers = 5;

    private readonly StringBuilder text = new();

    /// <summary>The worktree's HEAD, when it is the PR's head.</summary>
    /// <param name="git">The worktree.</param>
    /// <param name="pr">The PR.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">They differ.</exception>
    public static async Task<string> SameHeadAsync(IDodGit git, PullRequest pr, CancellationToken ct)
    {
        var head = await git.HeadAsync(ct);
        return head == pr.HeadRefOid ? head : throw new ToolStopException("head mismatch: push first");
    }

    public async Task<int> RunAsync(int number, CancellationToken ct)
    {
        var pr = await gitHub.PullRequestAsync(number, ct);
        var head = await SameHeadAsync(git, pr, ct);
        var gated = Definition.GatedRows(await Definition.RequiredAsync(git, head, Definition.Path, ct));
        var ids = gated.Select(row => row.Id).ToList();
        var table = TriggerTable.Parse(await Definition.RequiredAsync(git, head, Definition.TriggersPath, ct));
        var baseSha = await git.MergeBaseAsync("origin/master", ct)
            ?? throw new ToolStopException("HEAD shares no commit with origin/master");
        var baseText = await git.ShowAsync(baseSha, Definition.TriggersPath, ct);
        var baseTable = baseText is null ? null : TriggerTable.Parse(baseText);

        var diff = await git.DiffAsync(baseSha, head, ct);
        var files = FileDiff.Parse(diff);
        var triggered = Triggered(files, table, baseTable, ids);

        var prior = DoneBlock.Read(pr.Body);
        var rulings = Verdicts.Rulings(pr.Comments);
        var reviewed = prior?.Reviewed is { } sha && await git.IsAncestorOfHeadAsync(sha, ct) ? sha : null;
        var changes = reviewed is null ? [] : await git.ChangesAfterAsync(reviewed, ct);
        var forcing = changes.SelectMany(change => FileDiff.Parse(change.Diff))
            .FirstOrDefault(file => file.Path is Definition.Path or Definition.TriggersPath);
        var delta = reviewed is not null && forcing is null;

        Line(delta ? "mode: delta" : "mode: full");
        if (forcing is not null)
            Line($"a full review: the change since the reviewed {reviewed} edits {forcing.Path}");
        Line($"PR #{number}: {pr.Title}");
        Line($"head: {head}");
        Line($"base: {baseSha}");
        await PrintPullRequestAsync(pr, files, ct);

        List<DoneRow> draft;
        IEnumerable<string> decide;
        if (delta)
        {
            Line($"reviewed at: {reviewed}");
            var deltaFiles = changes.SelectMany(change => FileDiff.Parse(change.Diff)).ToList();
            var again = Triggered(deltaFiles, table, baseTable, ids);
            var listed = prior!.Rows.Select(row => row.Id).ToHashSet();
            decide = [.. prior.Rows.Where(row => !row.IsDone && !rulings.ContainsKey(row.Id)).Select(row => row.Id)
                .Concat(again.Keys.Where(id => !rulings.ContainsKey(id)))
                .Concat(triggered.Keys.Where(id => !listed.Contains(id)))
                .Distinct()];
            Section("Previous ## Done");
            Line(prior.Render());
            Section($"Changes since {reviewed![..7]}");
            foreach (var change in changes)
            {
                Line($"### {change.Commit} {change.Subject}");
                Line(change.Diff.TrimEnd('\n'));
            }

            draft = Draft(prior.Rows, decide.ToHashSet(), triggered, ids, row => rulings.ContainsKey(row.Id) ? row.Evidence : Pinned(row.Evidence, reviewed));
        }
        else
        {
            var listed = prior?.Rows ?? [];
            decide = [.. listed.Select(row => row.Id).Concat(triggered.Keys).Distinct()];
            draft = Draft(listed, decide.ToHashSet(), triggered, ids, row => row.Evidence);
        }

        var deciding = Order(decide, ids).ToList();
        Section(delta ? "Rows to decide again" : "Rows to decide");
        var sections = new RuleSections(git, head);
        foreach (var id in deciding)
            await PrintRowAsync(id, gated.FirstOrDefault(row => row.Id == id), triggered.GetValueOrDefault(id), sections, ct);

        PrintDiff(diff, files, deciding.SelectMany(id => triggered.GetValueOrDefault(id) ?? []), delta);

        draft = Verdicts.Ruled(draft, rulings);
        draft = await Verdicts.LookedAsync(draft, pr.Comments, table, git, ct);
        Section("Draft");
        Line(new DoneBlock(head, draft).Render());

        await output.WriteAsync(text.ToString().AsMemory(), ct);
        return 0;
    }

    private static Dictionary<string, List<Trigger>> Triggered(
        IReadOnlyList<FileDiff> files, TriggerTable table, TriggerTable? baseTable, IReadOnlyList<string> ids)
    {
        var triggered = table.Triggered(files, ids);
        foreach (var id in ids.Where(id => !table.RowIds.Contains(id)))
            triggered[id] = [new Trigger(null, $"no entry in {Definition.TriggersPath}")];
        if (baseTable is not null)
            TriggerTable.Merge(triggered, baseTable.Triggered(files, ids));
        return triggered;
    }

    private static IEnumerable<string> Order(IEnumerable<string> ids, IReadOnlyList<string> gated)
    {
        var all = ids.ToList();
        return gated.Where(all.Contains).Concat(all.Where(id => !gated.Contains(id)));
    }

    private static List<DoneRow> Draft(
        IReadOnlyList<DoneRow> listed, HashSet<string> decide, Dictionary<string, List<Trigger>> triggered, IReadOnlyList<string> ids, Func<DoneRow, string> carried)
    {
        var rows = listed.Select(row => decide.Contains(row.Id)
            ? row with { Verdict = "", Evidence = "" }
            : row with { Evidence = carried(row) }).ToList();
        var added = Order(triggered.Keys.Where(id => rows.TrueForAll(row => row.Id != id)), ids);
        rows.AddRange(added.Select(id => new DoneRow(id, "", DoneRow.Unclaimed, "")));
        return rows;
    }

    private static string Pinned(string evidence, string reviewed)
        => PinnedEvidence().IsMatch(evidence) ? evidence : $"{evidence} @{reviewed[..7]}";

    private async Task PrintPullRequestAsync(PullRequest pr, IReadOnlyList<FileDiff> files, CancellationToken ct)
    {
        Section("Body");
        Line(pr.Body.TrimEnd());
        Section("Comments");
        PrintComments(pr.Comments);
        foreach (var number in pr.ClosingIssues)
        {
            var issue = await gitHub.IssueAsync(number, ct);
            Section($"Issue #{issue.Number}: {issue.Title}");
            Line($"Opened by: {issue.Author}{OwnerMark(issue.TextCounts)}\n");
            Line(Quoted(issue.Body));
            PrintComments(issue.Comments);
        }

        Section("Changed paths");
        foreach (var file in files)
            Line(file.Path);
    }

    private static string Quoted(string body) => $"> {body.TrimEnd().ReplaceLineEndings("\n> ")}";

    private static string OwnerMark(bool counts) => counts ? "" : " (not the owner)";

    private void PrintComments(IReadOnlyList<Comment> comments)
    {
        foreach (var comment in comments)
        {
            Line($"### {comment.Author} {comment.Url}{OwnerMark(comment.ByOwner)}");
            Line(comment.ByOwner ? comment.Body.TrimEnd() : Quoted(comment.Body));
        }
    }

    private async Task PrintRowAsync(string id, DodRow? row, List<Trigger>? triggers, RuleSections sections, CancellationToken ct)
    {
        if (row is null)
        {
            Line($"### {id}: not a gated row of {Definition.Path}");
            return;
        }

        Line($"### {row.Id} ({row.Kind})");
        Line($"Triggered by: {Reasons(triggers ?? [])}");
        Line($"Trigger: {row.Trigger}");
        Line($"Obligation: {row.Obligation}");
        Line($"Rule: {row.Rule}");
        foreach (var resolved in await sections.ResolveAsync(row.Rule, ct))
        {
            Line($"#### {resolved.Source.Text}");
            Line(resolved.Sections is null ? "unresolved: read it yourself" : string.Join("\n\n", resolved.Sections).TrimEnd());
        }
    }

    private static string Reasons(List<Trigger> triggers)
    {
        if (triggers.Count == 0)
            return "listed in ## Done";
        var shown = string.Join("; ", triggers.Take(shownTriggers).Select(trigger => trigger.Reason));
        return triggers.Count > shownTriggers ? $"{shown}; and {triggers.Count - shownTriggers} more" : shown;
    }

    private void PrintDiff(string diff, IReadOnlyList<FileDiff> files, IEnumerable<Trigger> deciding, bool delta)
    {
        var lines = diff.Count(c => c == '\n');
        if (!delta && lines <= DiffLines)
        {
            Section("Diff");
            Line(diff.TrimEnd('\n'));
            return;
        }

        var paths = deciding.Select(trigger => trigger.Path).OfType<string>().ToHashSet();
        Section(delta ? "Diff of the files that triggered a row to decide again" : $"Diff of the files that triggered a row ({lines} lines in all)");
        foreach (var file in files.Where(file => paths.Contains(file.Path)))
            Line(file.Text);
    }

    private void Section(string title) => text.Append('\n').Append("## ").Append(title).Append("\n\n");

    private void Line(string line) => text.Append(line).Append('\n');

    [GeneratedRegex(" @[0-9a-f]{7}$")]
    private static partial Regex PinnedEvidence();
}
