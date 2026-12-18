using System.Text.RegularExpressions;

namespace Anichron.Tools.Land;

/// <summary>What a PR body's <c>## Done</c> says: the reviewed sha when every row is DONE, else why not.</summary>
/// <param name="Reviewed">The full sha of the <c>Reviewed at</c> line.</param>
/// <param name="Refusal">Why the section does not show the PR done.</param>
internal sealed record DoneSection(string? Reviewed, string? Refusal)
{
    public static DoneSection Read(string body)
    {
        var section = Section(body);
        if (section is null)
            return Refused("its body has no ## Done section");

        var reviewed = section.Select(line => Patterns.Reviewed().Match(line)).FirstOrDefault(match => match.Success);
        if (reviewed is null)
            return Refused("## Done has no 'Reviewed at <sha>.' line with the full sha");

        var rows = Rows(section);
        if (rows.Count == 0)
            return Refused("## Done has no verdict table: the header | Row | Verdict | Claim | Evidence | and a row");

        var open = rows.Find(row => row.Verdict != "DONE");
        return open is null
            ? new DoneSection(reviewed.Groups[1].Value, null)
            : Refused($"## Done row {open.Id} reads '{open.Verdict}', not DONE");
    }

    private static DoneSection Refused(string refusal) => new(null, refusal);

    private static List<string>? Section(string body)
    {
        List<string>? section = null;
        var fenced = false;
        foreach (var line in body.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (Patterns.Fence().IsMatch(line))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced)
                continue;

            if (!line.StartsWith("## ", StringComparison.Ordinal))
                section?.Add(line);
            else if (section is null)
                section = Patterns.DoneHeading().IsMatch(line) ? [] : null;
            else
                break;
        }

        return section;
    }

    private static List<Row> Rows(List<string> section)
    {
        var header = section.FindIndex(Patterns.TableHeader().IsMatch);
        if (header < 0 || section.ElementAtOrDefault(header + 1) is not { } rule || !Patterns.TableRule().IsMatch(rule))
            return [];

        return
        [
            .. section.Skip(header + 2)
                .TakeWhile(line => line.StartsWith('|'))
                .Select(line => line.Split('|'))
                .Select(cells => new Row(Cell(cells, 1), Cell(cells, 2))),
        ];
    }

    private static string Cell(string[] cells, int index) => cells.ElementAtOrDefault(index)?.Trim() ?? "";

    private sealed record Row(string Id, string Verdict);
}

internal static partial class Patterns
{
    [GeneratedRegex(@"^\s*```")]
    public static partial Regex Fence();

    [GeneratedRegex(@"^## Done\s*$")]
    public static partial Regex DoneHeading();

    [GeneratedRegex(@"^Reviewed at ([0-9a-f]{40})\.\s*$")]
    public static partial Regex Reviewed();

    [GeneratedRegex(@"^\| Row \| Verdict \| Claim \| Evidence \|\s*$")]
    public static partial Regex TableHeader();

    [GeneratedRegex(@"^\|[-:| ]+\s*$")]
    public static partial Regex TableRule();
}
