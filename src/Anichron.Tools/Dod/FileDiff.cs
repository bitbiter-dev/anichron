namespace Anichron.Tools.Dod;

/// <summary>One file's part of a diff.</summary>
/// <param name="Path">The file.</param>
/// <param name="Text">Its part of the diff.</param>
/// <param name="Lines">Its added and removed lines, without the sign.</param>
internal sealed record FileDiff(string Path, string Text, IReadOnlyList<string> Lines)
{
    private const string header = "diff --git a/";

    /// <summary>The files of a diff git wrote without renames, in order.</summary>
    /// <param name="diff">The diff.</param>
    public static IReadOnlyList<FileDiff> Parse(string diff)
    {
        var lines = diff.Split('\n');
        var starts = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith(header, StringComparison.Ordinal)).ToList();
        return [.. starts.Select((start, n) => File(lines[start..(n + 1 < starts.Count ? starts[n + 1] : lines.Length)]))];
    }

    private static FileDiff File(string[] part)
    {
        var path = part[0][header.Length..][..((part[0].Length - header.Length - " b/".Length) / 2)];
        var changed = part
            .SkipWhile(line => !line.StartsWith("@@", StringComparison.Ordinal))
            .Where(line => line is ['+' or '-', ..])
            .Select(line => line[1..]);
        return new FileDiff(path, string.Join('\n', part).TrimEnd('\n'), [.. changed]);
    }
}
