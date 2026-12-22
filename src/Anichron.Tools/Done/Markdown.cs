using System.Text.RegularExpressions;

namespace Anichron.Tools.Done;

/// <summary>The Markdown rules every tool reads by: one code fence and one table-cell split.</summary>
internal static partial class Markdown
{
    /// <summary>Whether each of <paramref name="lines"/> is code: a fence's opening or closing line, or one between them.</summary>
    /// <param name="lines">The lines.</param>
    public static bool[] InCode(IReadOnlyList<string> lines)
    {
        var code = new bool[lines.Count];
        var fenced = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var fence = FencePattern().IsMatch(lines[i]);
            code[i] = fenced || fence;
            fenced ^= fence;
        }

        return code;
    }

    /// <summary>A table line's cells, split on every <c>|</c> not written <c>\|</c>, each trimmed.</summary>
    /// <param name="line">The line.</param>
    public static string[] Cells(string line) => [.. Pipe().Split(line).Select(cell => cell.Trim())];

    [GeneratedRegex(@"^\s*```")]
    private static partial Regex FencePattern();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex Pipe();
}
