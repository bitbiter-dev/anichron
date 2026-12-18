using System.Text;

namespace Anichron.Tools.HandsOn;

internal static class DraggedPaths
{
    /// <summary>
    /// The paths on a line as Terminal writes a drag: split on blanks, a backslash taking the next character as it is,
    /// as bash's <c>read</c> without <c>-r</c> reads it.
    /// </summary>
    /// <param name="line">The line typed or dragged in.</param>
    public static IReadOnlyList<string> Split(string line)
    {
        var paths = new List<string>();
        var path = new StringBuilder();
        var started = false;
        var escaped = false;
        foreach (var c in line)
        {
            if (!escaped && c is ' ' or '\t')
            {
                if (started)
                    paths.Add(path.ToString());
                path.Clear();
                started = false;
                continue;
            }

            started = true;
            escaped = !escaped && c == '\\';
            if (!escaped)
                path.Append(c);
        }

        if (started)
            paths.Add(path.ToString());
        return paths;
    }
}
