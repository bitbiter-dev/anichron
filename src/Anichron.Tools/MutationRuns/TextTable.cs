namespace Anichron.Tools.MutationRuns;

/// <summary>A titled table in aligned plain text.</summary>
internal static class TextTable
{
    /// <summary>The table's lines and an empty one after it, or none when it has no row.</summary>
    /// <param name="title">Its title.</param>
    /// <param name="header">Its columns.</param>
    /// <param name="rows">Its rows, a cell for each column.</param>
    public static IEnumerable<string> Of(string title, IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        IReadOnlyList<string>[] lines = [header, .. rows];
        if (lines.Length == 1)
            return [];
        var widths = header.Select((_, column) => lines.Max(line => line[column].Length)).ToList();
        return [title, .. lines.Select(line => $"  {string.Join("  ", line.Zip(widths, (cell, width) => cell.PadRight(width)))}".TrimEnd()), ""];
    }
}
