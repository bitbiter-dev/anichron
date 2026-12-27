using System.Text;

namespace Anichron.Tools.Terminal;

internal static class DraggedPaths
{
    /// <summary>The line <see cref="Split"/> reads as <paramref name="paths"/>.</summary>
    /// <param name="paths">The paths.</param>
    public static string Join(IEnumerable<string> paths)
        => string.Join(' ', paths.Select(path => $"'{path.Replace("'", @"'\''", StringComparison.Ordinal)}'"));

    /// <summary>
    /// The paths on a line as a terminal that escapes a drag writes it, read much as a shell reads words: split on blanks, a backslash
    /// taking the next character as it is, <c>'…'</c> taken as it is, <c>"…"</c> with a backslash taking only
    /// <c>"</c> or <c>\</c>, and a word's leading <c>~</c> before <c>/</c> or its end the home folder.
    /// </summary>
    /// <param name="line">The line typed or dragged in.</param>
    /// <param name="home">The home folder a leading <c>~</c> stands for.</param>
    public static IReadOnlyList<string> Split(string line, string home)
    {
        var paths = new List<string>();
        var path = new StringBuilder();
        var started = false;
        char? quote = null;
        var i = 0;
        while (i < line.Length)
        {
            var c = line[i++];
            var next = i < line.Length ? line[i] : (char?)null;
            if (quote == '\'')
            {
                if (c == '\'')
                    quote = null;
                else
                    path.Append(c);
            }
            else if (quote == '"')
            {
                if (c == '"')
                    quote = null;
                else if (c == '\\' && next is '"' or '\\')
                    path.Append(line[i++]);
                else
                    path.Append(c);
            }
            else if (c is ' ' or '\t')
            {
                if (started)
                    paths.Add(path.ToString());
                path.Clear();
                started = false;
            }
            else if (c == '\\')
            {
                started = true;
                if (next is { } escaped)
                {
                    path.Append(escaped);
                    i++;
                }
            }
            else if (c is '\'' or '"')
            {
                started = true;
                quote = c;
            }
            else
            {
                if (c == '~' && !started && next is null or '/' or ' ' or '\t')
                    path.Append(home);
                else
                    path.Append(c);
                started = true;
            }
        }

        if (started)
            paths.Add(path.ToString());
        return paths;
    }
}
