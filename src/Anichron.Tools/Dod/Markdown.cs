using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>What the tool reads of Markdown outside its parsers.</summary>
internal static partial class Markdown
{
    /// <summary>A code fence's opening or closing line.</summary>
    public static Regex Fence => FencePattern();

    /// <summary>A table line's cells, split on every <c>|</c> not written <c>\|</c>, each trimmed.</summary>
    /// <param name="line">The line.</param>
    public static string[] Cells(string line) => [.. Pipe().Split(line).Select(cell => cell.Trim())];

    [GeneratedRegex(@"^\s*```")]
    private static partial Regex FencePattern();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex Pipe();
}
