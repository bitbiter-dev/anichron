using System.Collections.Concurrent;

namespace Anichron.Tools.Tests.Unit.Terminal;

/// <summary>An input whose characters arrive when the test writes them, and that ends when the test ends it.</summary>
internal sealed class HeldReader : TextReader
{
    private readonly BlockingCollection<char> chars = [];

    public void Write(string text)
    {
        foreach (var c in text)
            chars.Add(c);
    }

    public void End() => chars.CompleteAdding();

    public override int Read() => chars.TryTake(out var c, Timeout.Infinite) ? c : -1;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !chars.IsAddingCompleted)
            End();
        base.Dispose(disposing);
    }
}
