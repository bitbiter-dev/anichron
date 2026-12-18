using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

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
/// A PR body's <c>## Done</c> section (<c>.claude/docs/definition-of-done.md</c>, "<c>## Done</c>"): its
/// <c>Reviewed at</c> sha and its table, outside code fences.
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
        if (Find(lines) is not var (start, end))
            return null;

        var section = lines[start..end];
        var reviewed = section.Select(line => ReviewedLine().Match(line)).FirstOrDefault(match => match.Success)?.Groups[1].Value;
        var (from, to) = Table(section);
        return new DoneBlock(
            reviewed,
            [.. section[from..to].Select(Cells.Split).Where(cells => cells.Length >= 6).Select(cells => new DoneRow(cells[1], cells[2], cells[3], cells[4]))]);
    }

    /// <summary><paramref name="body"/> with its <c>## Done</c> table holding <paramref name="rows"/>.</summary>
    /// <param name="body">A PR body whose <c>## Done</c> section has a table.</param>
    /// <param name="rows">The new rows.</param>
    public static string Replace(string body, IReadOnlyList<DoneRow> rows)
    {
        var lines = Lines(body);
        var (start, end) = Find(lines)!.Value;
        var section = lines[start..end];
        var (from, to) = Table(section);
        return string.Join('\n', [.. lines[..(start + from)], .. rows.Select(row => row.Line), .. lines[(start + to)..]]);
    }

    /// <summary>The block as the reviewer returns it.</summary>
    public string Render()
        => string.Join('\n', ["## Done", "", .. Reviewed is null ? Array.Empty<string>() : [$"Reviewed at {Reviewed}.", ""], TableHeader, TableRule, .. Rows.Select(row => row.Line)]);

    private static string[] Lines(string body) => body.Replace("\r", "", StringComparison.Ordinal).Split('\n');

    private static (int Start, int End)? Find(string[] lines)
    {
        int? start = null;
        var fenced = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (Fence().IsMatch(lines[i]))
                fenced = !fenced;
            else if (!fenced && lines[i].StartsWith("## ", StringComparison.Ordinal) && start is { } found)
                return (found, i);
            else if (!fenced && lines[i].TrimEnd() == "## Done")
                start = i + 1;
        }

        return start is { } open ? (open, lines.Length) : null;
    }

    private static (int From, int To) Table(string[] section)
    {
        var header = Array.FindIndex(section, line => line.TrimEnd() == TableHeader);
        if (header < 0 || header + 1 >= section.Length || !section[header + 1].StartsWith("|-", StringComparison.Ordinal))
            return (section.Length, section.Length);
        var to = header + 2;
        while (to < section.Length && section[to].StartsWith('|'))
            to++;
        return (header + 2, to);
    }

    [GeneratedRegex(@"^\s*```")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^Reviewed at ([0-9a-f]{40})\.\s*$")]
    private static partial Regex ReviewedLine();
}
