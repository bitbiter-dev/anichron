using Anichron.Tools.HandsOn;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class DraggedPathsTests
{
    [Theory]
    [InlineData("", new string[0])]
    [InlineData("   \t ", new string[0])]
    [InlineData("/a/b.png", new[] { "/a/b.png" })]
    [InlineData("  /a  /b\t/c  ", new[] { "/a", "/b", "/c" })]
    [InlineData(@"/with\ space/shot\ one.PNG /b.HEIC", new[] { "/with space/shot one.PNG", "/b.HEIC" })]
    [InlineData(@"a\\b c\'d 'e f'", new[] { @"a\b", "c'd", "'e", "f'" })]
    [InlineData(@"\ ", new[] { " " })]
    [InlineData(@"end\", new[] { "end" })]
    public void ALine_SplitsAsTerminalEscapesADrag(string line, string[] paths)
        => DraggedPaths.Split(line).Should().Equal(paths);
}
