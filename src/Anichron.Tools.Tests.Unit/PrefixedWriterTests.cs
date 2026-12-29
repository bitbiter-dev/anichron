namespace Anichron.Tools.Tests.Unit;

public sealed class PrefixedWriterTests : IAsyncDisposable
{
    private readonly StringWriter inner = new() { NewLine = "\n" };
    private readonly PrefixedWriter writer;

    public PrefixedWriterTests() => writer = new PrefixedWriter(inner, "tool: ") { NewLine = "\n" };

    public async ValueTask DisposeAsync()
    {
        await writer.DisposeAsync();
        await inner.DisposeAsync();
    }

    [Fact]
    public async Task EachLine_StartsWithThePrefix()
    {
        await writer.WriteLineAsync("first\nsecond".AsMemory(), TestContext.Current.CancellationToken);
        await writer.WriteLineAsync("third".AsMemory(), TestContext.Current.CancellationToken);

        inner.ToString().Should().Be("tool: first\ntool: second\ntool: third\n");
    }

    [Fact]
    public void ALineWrittenInParts_IsPrefixedOnce()
    {
        writer.Write("fir");
        writer.Write("");
        writer.WriteLine("st");

        inner.ToString().Should().Be("tool: first\n");
    }

    [Fact]
    public void NothingWritten_WritesNoPrefix()
    {
        writer.Write("");

        inner.ToString().Should().BeEmpty();
    }

    [Fact]
    public void WhatCannotBeWritten_IsLost()
    {
        var gone = Substitute.For<TextWriter>();
        gone.When(terminal => terminal.Write(Arg.Any<char>())).Throw(new IOException("Input/output error"));
        gone.When(terminal => terminal.Write(Arg.Any<string>())).Throw(new IOException("Input/output error"));
        using var orphan = new PrefixedWriter(gone, "tool: ");

        FluentActions.Invoking(() => orphan.WriteLine("removing")).Should().NotThrow();
    }

    [Fact]
    public void ItsEncoding_IsTheInnerWritersOne()
        => writer.Encoding.Should().Be(inner.Encoding);
}
