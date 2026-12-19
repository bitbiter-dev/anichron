using System.Text.RegularExpressions;

namespace Anichron.Tools.Done;

/// <summary>A row of a PR's <c>## Done</c> table.</summary>
/// <param name="Id">The DoD row.</param>
/// <param name="Verdict"><c>DONE</c>, <c>MISSING</c>, or empty while undecided.</param>
/// <param name="Claim">The author's claim, or <c>—</c>.</param>
/// <param name="Evidence">What the verdict cites.</param>
internal sealed record DoneRow(string Id, string Verdict, string Claim, string Evidence)
{
    public const string Done = "DONE";

    public const string Missing = "MISSING";

    public const string Unclaimed = "—";

    public bool IsDone => Verdict == Done;

    public string Line => $"| {Id} | {Verdict} | {Claim} | {Evidence} |";
}

/// <summary>
/// A PR body's <c>## Done</c> section (<c>.claude/docs/definition-of-done.md</c>, "<c>## Done</c>"), as land and dod
/// both read it: the first <c>## Done</c> heading outside a code fence, up to the next <c>## </c> heading, its fenced
/// lines left out. In it, the first <c>Reviewed at</c> line, and the table: the header, a rule line, then each line
/// starting <c>|</c>, a missing cell read as empty.
/// </summary>
/// <param name="Reviewed">The <c>Reviewed at</c> sha, or <c>null</c>.</param>
/// <param name="Rows">The table's rows.</param>
internal sealed partial record DoneBlock(string? Reviewed, IReadOnlyList<DoneRow> Rows)
{
    public const string TableHeader = "| Row | Verdict | Claim | Evidence |";

    public const string TableRule = "|---|---|---|---|";

    /// <summary>The body's block, or <c>null</c> when it has no <c>## Done</c> section.</summary>
    /// <param name="body">The PR body.</param>
    public static DoneBlock? Read(string body)
    {
        var lines = Lines(body);
        if (Find(lines) is not { } table)
            return null;

        var reviewed = table.Section.Select(i => ReviewedLine().Match(lines[i])).FirstOrDefault(match => match.Success)?.Groups[1].Value;
        return new DoneBlock(reviewed, [.. table.Rows.Select(i => Row(Markdown.Cells(lines[i])))]);
    }

    /// <summary>Why the block does not show the PR done, or <c>null</c> when every row is DONE at a reviewed sha.</summary>
    /// <param name="block">The body's block, or <c>null</c> when it has none.</param>
    public static string? Refusal(DoneBlock? block)
    {
        if (block is null)
            return "its body has no ## Done section";
        if (block.Reviewed is null)
            return "## Done has no 'Reviewed at <sha>.' line with the full sha";
        if (block.Rows.Count == 0)
            return $"## Done has no verdict table: the header {TableHeader} and a row";
        return block.Rows.FirstOrDefault(row => !row.IsDone) is { } open
            ? $"## Done row {open.Id} reads '{open.Verdict}', not DONE"
            : null;
    }

    /// <summary><paramref name="body"/> with <paramref name="rows"/> under its <c>## Done</c> table's rule line, in place of its rows.</summary>
    /// <param name="body">A PR body whose <c>## Done</c> section has a table.</param>
    /// <param name="rows">The new rows.</param>
    public static string Replace(string body, IReadOnlyList<DoneRow> rows)
    {
        var lines = Lines(body);
        var table = Find(lines)!;
        var old = table.Rows.ToHashSet();
        var replaced = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!old.Contains(i))
                replaced.Add(lines[i]);
            if (i == table.Rule)
                replaced.AddRange(rows.Select(row => row.Line));
        }

        return string.Join('\n', replaced);
    }

    /// <summary>The block as the reviewer returns it.</summary>
    public string Render()
        => string.Join('\n', ["## Done", "", $"Reviewed at {Reviewed}.", "", TableHeader, TableRule, .. Rows.Select(row => row.Line)]);

    private static string[] Lines(string body) => body.Replace("\r", "", StringComparison.Ordinal).Split('\n');

    private static DoneRow Row(string[] cells)
    {
        string Cell(int index) => cells.ElementAtOrDefault(index) ?? "";
        return new DoneRow(Cell(1), Cell(2), Cell(3), Cell(4));
    }

    private static Table? Find(string[] lines)
    {
        List<int>? section = null;
        var fenced = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var fence = Markdown.Fence.IsMatch(lines[i]);
            fenced ^= fence;
            if (fence || fenced)
                continue;

            if (!lines[i].StartsWith("## ", StringComparison.Ordinal))
                section?.Add(i);
            else if (section is null)
                section = lines[i].TrimEnd() == "## Done" ? [] : null;
            else
                break;
        }

        if (section is null)
            return null;
        var header = section.FindIndex(i => lines[i].TrimEnd() == TableHeader);
        return header >= 0 && header + 1 < section.Count && RuleLine().IsMatch(lines[section[header + 1]])
            ? new Table(section, section[header + 1], [.. section.Skip(header + 2).TakeWhile(i => lines[i].StartsWith('|'))])
            : new Table(section, null, []);
    }

    [GeneratedRegex(@"^Reviewed at ([0-9a-f]{40})\.\s*$")]
    private static partial Regex ReviewedLine();

    [GeneratedRegex(@"^\|[-:| ]+\s*$")]
    private static partial Regex RuleLine();

    /// <summary>Where the section's lines, its table's rule line and its rows are in the body.</summary>
    /// <param name="Section">The section's lines outside a fence.</param>
    /// <param name="Rule">The table's rule line, or <c>null</c> when it has no table.</param>
    /// <param name="Rows">The table's rows.</param>
    private sealed record Table(List<int> Section, int? Rule, List<int> Rows);
}
