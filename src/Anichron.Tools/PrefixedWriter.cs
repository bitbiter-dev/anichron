using System.Text;

namespace Anichron.Tools;

/// <summary>
/// Writes to <paramref name="inner"/> with <paramref name="prefix"/> before each line. What cannot be written is lost
/// without an error, as when the terminal is gone, so that nothing a tool says keeps it from cleaning up.
/// </summary>
/// <param name="inner">Where the lines go.</param>
/// <param name="prefix">What starts each line.</param>
internal sealed class PrefixedWriter(TextWriter inner, string prefix) : TextWriter
{
    private bool lineStart = true;

    public override Encoding Encoding => inner.Encoding;

    public override void Write(char value)
    {
        try
        {
            if (lineStart)
                inner.Write(prefix);
            inner.Write(value);
        }
        catch (IOException)
        {
            // Nobody is left to read it.
        }

        lineStart = value == '\n';
    }
}
