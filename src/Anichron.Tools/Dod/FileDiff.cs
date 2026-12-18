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
        var files = new List<FileDiff>();
        string? path = null;
        var text = new List<string>();
        var lines = new List<string>();
        var hunks = false;
        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith(header, StringComparison.Ordinal))
            {
                Flush();
                path = line[header.Length..][..((line.Length - header.Length - " b/".Length) / 2)];
                hunks = false;
            }
            else if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                hunks = true;
            }
            else if (hunks && line.Length > 0 && line[0] is '+' or '-')
            {
                lines.Add(line[1..]);
            }

            text.Add(line);
        }

        Flush();
        return files;

        void Flush()
        {
            if (path is not null)
                files.Add(new FileDiff(path, string.Join('\n', text).TrimEnd('\n'), [.. lines]));
            text.Clear();
            lines.Clear();
        }
    }
}
