using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class DisplayTests
{
    private static string Wrapped(int width, string lead, string text) => new Display(new Ink(false), () => width).Wrapped(lead, text.Split(' '), " ");

    [Theory]
    [InlineData(9, "Do ab cde")]
    [InlineData(8, "Do ab\n   cde")]
    [InlineData(4, "Do ab\n   cde")]
    public void AText_BreaksBetweenItsWords_AndGoesOnUnderTheFirst(int width, string expected)
        => Wrapped(width, "Do ", "ab cde").Should().Be(expected);

    [Fact]
    public void ARow_IsFilledAgainAfterABreak() => Wrapped(5, "", "aaaa b cc dd").Should().Be("aaaa\nb cc\ndd");

    [Fact]
    public void Colours_TakeNoRoom() => Wrapped(5, "\u001b[1mD\u001b[0m ", "\u001b[31ma\u001b[0m b").Should().Be("\u001b[1mD\u001b[0m \u001b[31ma\u001b[0m b");

    [Fact]
    public void AWideCharacter_TakesTwoColumns() => Wrapped(5, "", "写写 ab").Should().Be("写写\nab");

    [Fact]
    public void ALog_AddsEachView_Unwrapped()
        => Display.Log.Draw([new Row("Do ", new string('a', 300) + " b"), Row.Blank]).Should().Be($"\nDo {new string('a', 300)} b\n\n");

    [Fact]
    public void ATerminal_IsClearedForEachView()
        => new Display(new Ink(false), () => 80).Draw([new Row("Do ", "a")]).Should().Be("\u001b[H\r \u001b[J\rDo a\n");
}
