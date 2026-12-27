using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class PromptsTests
{
    [Fact]
    public async Task AnAskedLine_IsNotLeftByEsc()
        => (await new Prompts(new ScriptedKeys($"a{ScriptedKeys.Esc}b\n"), TextWriter.Null, TimeSpan.Zero)
                .AskAsync("Which?", TestContext.Current.CancellationToken))
            .Should().Be("ab");

    [Fact]
    public async Task ALine_IsReadAfterThePromptsLastRow()
    {
        var keys = Substitute.For<IKeys>();
        keys.ReadLineAsync("Which? ", "", false, Arg.Any<CancellationToken>()).Returns(new Line("a", false));
        await using var output = new StringWriter();

        (await new Prompts(keys, output, TimeSpan.Zero).AskAsync("1 a\nWhich?", TestContext.Current.CancellationToken)).Should().Be("a");

        output.ToString().Should().Be("1 a\nWhich? ");
    }

    [Theory]
    [InlineData("one\n\n two\n", "one two")]
    [InlineData(" one  two ", " one  two ")]
    public async Task ALineWithAPaste_IsOneLine_ItsBreaksBlanks(string pasted, string expected)
        => (await new Prompts(new ScriptedKeys(new ScriptedKeys.Paste(pasted), "\n"), TextWriter.Null, TimeSpan.Zero)
                .EditAsync("Note:", "", TestContext.Current.CancellationToken))
            .Should().Be(new Line(expected, false));

    [Fact]
    public async Task ALineLeftWithEsc_KeepsItsPaste()
        => (await new Prompts(new ScriptedKeys(new ScriptedKeys.Paste("one\ntwo"), $"{ScriptedKeys.Esc}"), TextWriter.Null, TimeSpan.Zero)
                .EditAsync("Note:", "", TestContext.Current.CancellationToken))
            .Should().Be(new Line("one two", true));

    [Fact]
    public async Task AskedLines_AreThoseOfThePaste()
        => (await new Prompts(new ScriptedKeys(new ScriptedKeys.Paste("one\n\n  two\n"), "\n"), TextWriter.Null, TimeSpan.Zero)
                .AskLinesAsync(">", TestContext.Current.CancellationToken))
            .Should().Equal("one", "", "  two", "");

    [Fact]
    public async Task AskedLines_AreNotLeftByEsc()
        => (await new Prompts(new ScriptedKeys($"a{ScriptedKeys.Esc}b\n"), TextWriter.Null, TimeSpan.Zero)
                .AskLinesAsync(">", TestContext.Current.CancellationToken))
            .Should().Equal("ab");
}
