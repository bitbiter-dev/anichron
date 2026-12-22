using System.Text;

namespace Anichron.Tools;

/// <summary>Writes to <paramref name="inner"/> with <paramref name="prefix"/> before each line.</summary>
/// <param name="inner">Where the lines go.</param>
/// <param name="prefix">What starts each line.</param>
internal sealed class PrefixedWriter(TextWriter inner, string prefix) : TextWriter
{
    private bool lineStart = true;

    public override Encoding Encoding => inner.Encoding;

    public override void Write(char value)
    {
        if (lineStart)
            inner.Write(prefix);
        inner.Write(value);
        lineStart = value == '\n';
    }
}
