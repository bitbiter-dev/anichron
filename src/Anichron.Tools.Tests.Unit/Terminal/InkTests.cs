using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class InkTests
{
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "", true)]
    [InlineData(true, "1", false)]
    [InlineData(false, null, false)]
    public void ItColours_OnATerminal_UnlessToldNotTo(bool isTerminal, string? noColor, bool coloured)
        => Ink.For(isTerminal, name => name == "NO_COLOR" ? noColor : "other").IsOn.Should().Be(coloured);

    [Fact]
    public void AnErrorIsRed_AndAWarningYellow()
    {
        var ink = new Ink(true);

        ink.Error("no").Should().Be("\u001b[31mno\u001b[0m");
        ink.Warning("careful").Should().Be("\u001b[33mcareful\u001b[0m");
    }

    [Fact]
    public void WhenOff_ATextStaysAsItIs() => new Ink(false).Error("no").Should().Be("no");
}
