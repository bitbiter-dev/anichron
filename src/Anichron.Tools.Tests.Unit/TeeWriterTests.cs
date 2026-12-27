using System.Text;

namespace Anichron.Tools.Tests.Unit;

public sealed class TeeWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AChunk_ReachesBothWritersWhole_ThroughASynchronizedWriterToo()
    {
        await using var first = new Chunks();
        await using var second = new Chunks();
        await using var tee = new TeeWriter(first, second);

        await TextWriter.Synchronized(tee).WriteAsync("one chunk\nof two lines".AsMemory(), Ct);

        first.Written.Should().Equal("one chunk\nof two lines");
        second.Written.Should().Equal("one chunk\nof two lines");
    }

    [Fact]
    public void ACharacter_ReachesBothWriters()
    {
        using var first = new StringWriter();
        using var second = new StringWriter();
        using var tee = new TeeWriter(first, second);

        tee.Write('a');

        (first.ToString(), second.ToString()).Should().Be(("a", "a"));
    }

    private sealed class Chunks : TextWriter
    {
        public List<string> Written { get; } = [];

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => Written.Add($"{value}");

        public override void Write(ReadOnlySpan<char> buffer) => Written.Add(buffer.ToString());
    }
}
