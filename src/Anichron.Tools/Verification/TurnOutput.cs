using Anichron.Tools.Processes;
using System.Text;

namespace Anichron.Tools.Verification;

/// <summary>
/// Takes the output of a check that runs in a <c>light-turn</c>. The first lines are the turn's own, while it waits: they
/// are said at once with the check's name and give the check its times. The rest is the check's.
/// </summary>
/// <param name="name">The check.</param>
/// <param name="check">Gets the times.</param>
/// <param name="say">Where the turn's lines go; several checks write there at once, each line in one call.</param>
/// <param name="rest">Where the check's output goes.</param>
internal sealed class TurnOutput(string name, RunningCheck check, TextWriter say, TextWriter rest) : TextWriter
{
    private const string turns = $"{LightLock.Tool}: ";

    private readonly StringBuilder line = new();
    private bool over;

    public override Encoding Encoding => rest.Encoding;

    public override void Write(char value) => Write([value]);

    public override void Write(ReadOnlySpan<char> buffer)
    {
        var left = buffer;
        while (!over && left.IndexOf('\n') is var end and >= 0)
        {
            line.Append(left[..(end + 1)]);
            EndLine();
            left = left[(end + 1)..];
        }

        if (over)
            rest.Write(left);
        else
            line.Append(left);
    }

    /// <summary>Passes on a last line that nothing ended.</summary>
    public void End() => rest.Write(line);

    private void EndLine()
    {
        var text = line.ToString();
        line.Clear();
        if (text.StartsWith(turns, StringComparison.Ordinal))
        {
            say.WriteLine($"{name}: {text[turns.Length..^1]}");
            if (text.StartsWith(LightLock.Waits, StringComparison.Ordinal))
                check.MarkWaiting();
            over = text == $"{LightLock.Taken}\n";
        }
        else
        {
            rest.Write(text);
            over = true;
        }

        if (over)
            check.MarkStarted();
    }
}
