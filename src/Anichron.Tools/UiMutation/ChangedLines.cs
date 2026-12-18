using System.Globalization;

namespace Anichron.Tools.UiMutation;

/// <summary>A range of lines, both ends included.</summary>
/// <param name="From">The first line.</param>
/// <param name="To">The last line.</param>
internal sealed record LineRange(int From, int To)
{
    /// <summary>Every line of a file.</summary>
    public static LineRange Whole => new(0, int.MaxValue);
}

/// <summary>The lines of a file's old version that a no-context diff's hunks touch.</summary>
internal static class ChangedLines
{
    /// <summary>
    /// Each hunk of <paramref name="diff"/> as old lines, by whole lines where Stryker's differ works by characters:
    /// an insertion touches the line it lands on, a deletion also the line it ends on.
    /// </summary>
    /// <param name="diff">A unified diff with no context lines.</param>
    public static IEnumerable<LineRange> Of(string diff)
    {
        foreach (var line in diff.Split('\n'))
        {
            if (!line.StartsWith("@@ ", StringComparison.Ordinal))
                continue;
            var fields = line.Split(' ');
            var (start, removed) = Span(fields[1][1..]);
            var (_, added) = Span(fields[2][1..]);
            if (removed == 0)
                yield return new LineRange(start + 1, start + 1);
            else
                yield return new LineRange(start, added == 0 ? start + removed : start + removed - 1);
        }
    }

    private static (int Start, int Count) Span(string field)
    {
        var parts = field.Split(',');
        return (Number(parts[0]), parts.Length > 1 ? Number(parts[1]) : 1);
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
