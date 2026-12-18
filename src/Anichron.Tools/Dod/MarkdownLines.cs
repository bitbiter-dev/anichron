using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>A Markdown file's lines, with the headings and bold lead-ins a Rule pointer names.</summary>
internal sealed partial class MarkdownLines
{
    private readonly string[] lines;
    private readonly Line[] parsed;

    private MarkdownLines(string[] lines)
    {
        this.lines = lines;
        parsed = new Line[lines.Length];
        var fenced = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var fence = Fence().IsMatch(lines[i]);
            parsed[i] = fenced || fence ? Line.Code : Read(lines[i], i == 0 || lines[i - 1].Trim().Length == 0);
            fenced ^= fence;
        }
    }

    public static MarkdownLines Of(string text) => new(text.Replace("\r", "", StringComparison.Ordinal).Split('\n'));

    /// <summary>The sections <paramref name="names"/> point to, or <c>null</c> when one is not there.</summary>
    /// <param name="names">Each group nested in the one before.</param>
    public List<string>? Sections(IReadOnlyList<IReadOnlyList<string>> names)
    {
        List<(int Start, int End)> scopes = [(-1, lines.Length)];
        foreach (var group in names)
        {
            var next = new List<(int Start, int End)>();
            foreach (var (start, end) in scopes)
            {
                foreach (var name in group)
                {
                    var found = Find(name, start + 1, end);
                    if (found < 0)
                        return null;
                    next.Add((found, End(found, end)));
                }
            }

            scopes = next;
        }

        return [.. scopes.Select(scope => Text(scope.Start, scope.End))];
    }

    /// <summary>The text before the first heading below the title.</summary>
    public string Intro()
    {
        var end = Array.FindIndex(parsed, line => line.Level >= 2);
        return Text(0, end < 0 ? lines.Length : end);
    }

    /// <summary>A script's leading comment block, after any shebang, or <c>null</c> when it has none.</summary>
    public string? Header()
    {
        var start = lines[0].StartsWith("#!", StringComparison.Ordinal) ? 1 : 0;
        var end = start;
        while (end < lines.Length && lines[end].StartsWith('#'))
            end++;
        return end > start ? Text(start, end) : null;
    }

    private int Find(string name, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (parsed[i].Name?.StartsWith(name, StringComparison.Ordinal) == true)
                return i;
        }

        return -1;
    }

    private int End(int at, int end)
    {
        var line = parsed[at];
        for (var i = at + 1; i < end; i++)
        {
            if (Ends(line, parsed[i]))
                return i;
        }

        return end;
    }

    private static bool Ends(Line section, Line next)
    {
        if (next.Level > 0)
            return section.Level == 0 || next.Level <= section.Level;
        if (section.Level > 0 || !next.Starts)
            return false;
        return section.Depth == 0 ? next.Depth == 0 && next.Name is not null : next.Depth <= section.Depth;
    }

    private string Text(int start, int end) => string.Join('\n', lines[start..end]);

    private static Line Read(string text, bool afterBlank)
    {
        var heading = Heading().Match(text);
        if (heading.Success)
            return new Line(heading.Groups[1].Length, 0, true, heading.Groups[2].Value);

        var item = ListItem().Match(text);
        var indent = text.Length - text.TrimStart().Length;
        var depth = item.Success ? 1 + indent : indent;
        var leadIn = LeadIn().Match(text);
        return new Line(0, depth, item.Success || (afterBlank && text.Trim().Length > 0), leadIn.Success ? leadIn.Groups[1].Value : null);
    }

    /// <summary>What a line is, outside code.</summary>
    /// <param name="Level">The heading's level, 0 for any other line.</param>
    /// <param name="Depth">0 for a paragraph, 1 and more for a list item by its indent.</param>
    /// <param name="Starts">Whether the line starts a block.</param>
    /// <param name="Name">The heading's text or the bold lead-in's.</param>
    private sealed record Line(int Level, int Depth, bool Starts, string? Name)
    {
        public static Line Code { get; } = new(0, int.MaxValue, false, null);
    }

    [GeneratedRegex(@"^\s*```")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*(?:[-*+]|\d+\.)\s")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"^\s*(?:(?:[-*+]|\d+\.)\s+)?\*\*(.+?)\*\*")]
    private static partial Regex LeadIn();
}
