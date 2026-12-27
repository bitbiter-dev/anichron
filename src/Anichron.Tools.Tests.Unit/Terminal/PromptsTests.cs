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
}
