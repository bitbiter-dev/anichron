using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class DraggedPathsTests
{
    private const string Home = "/Users/me";

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("   \t ", new string[0])]
    [InlineData("/a/b.png", new[] { "/a/b.png" })]
    [InlineData("  /a  /b\t/c  ", new[] { "/a", "/b", "/c" })]
    [InlineData(@"/with\ space/shot\ one.PNG /b.HEIC", new[] { "/with space/shot one.PNG", "/b.HEIC" })]
    [InlineData(@"a\\b c\'d", new[] { @"a\b", "c'd" })]
    [InlineData(@"\ ", new[] { " " })]
    [InlineData(@"end\", new[] { "end" })]
    public void ALine_SplitsAsTerminalEscapesADrag(string line, string[] paths)
        => DraggedPaths.Split(line, Home).Should().Equal(paths);

    [Theory]
    [InlineData("'/a b/c' \"/d e\"", new[] { "/a b/c", "/d e" })]
    [InlineData(@"""a\""b\\c\d""", new[] { @"a""b\c\d" })]
    [InlineData(@"'a\b'", new[] { @"a\b" })]
    [InlineData("''", new[] { "" })]
    [InlineData("a'b c'd", new[] { "ab cd" })]
    [InlineData("'a\"b' \"a'b\"", new[] { "a\"b", "a'b" })]
    [InlineData("'open quote", new[] { "open quote" })]
    [InlineData(@"""open\", new[] { @"open\" })]
    public void QuotedWords_ReadAsAShellReadsThem(string line, string[] paths)
        => DraggedPaths.Split(line, Home).Should().Equal(paths);

    [Theory]
    [InlineData("~/shot.png", new[] { "/Users/me/shot.png" })]
    [InlineData("~", new[] { "/Users/me" })]
    [InlineData("~ /b", new[] { "/Users/me", "/b" })]
    [InlineData("~\t/b", new[] { "/Users/me", "/b" })]
    [InlineData("~x a~ a/~/b", new[] { "~x", "a~", "a/~/b" })]
    [InlineData(@"'~/q' ""~/x"" \~/e", new[] { "~/q", "~/x", "~/e" })]
    [InlineData("''~/a", new[] { "~/a" })]
    public void ALeadingTilde_IsTheHomeFolder_OnlyUnquotedAtAWordsStart(string line, string[] paths)
        => DraggedPaths.Split(line, Home).Should().Equal(paths);
}
