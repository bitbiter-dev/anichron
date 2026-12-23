using Anichron.Worker.Files;

namespace Anichron.Worker.Tests.Unit.Files;

public sealed class OriginalPathTests
{
    [Theory]
    [InlineData("/data/originals/mira/a.jpg", true)]
    [InlineData("/data/originals/alice/a.jpg", false)]
    [InlineData("/data/proxies/ab/x/preview.jpg", false)]
    [InlineData("/data/originals/mira/A.jpg", false)]
    [InlineData("/data/originals/mira/a.jpg (deleted)", false)]
    [InlineData(null, false)]
    public void IsExactly_RealPath_MatchesOnlyTheRootJoinedWithThePath(string? realPath, bool exact)
        => OriginalPath.IsExactly("/data/originals/mira", "a.jpg", realPath).Should().Be(exact);

    [Fact]
    public void IsExactly_NestedPath_JoinsWithOneSlash()
        => OriginalPath.IsExactly("/data/originals/mira", "2024/06/a.jpg", "/data/originals/mira/2024/06/a.jpg").Should().BeTrue();

    [Fact]
    public void IsExactly_PathThatLeavesTheRoot_IsNeverExact()
        => OriginalPath.IsExactly("/data/originals/mira", "../alice/a.jpg", "/data/originals/alice/a.jpg").Should().BeFalse();
}
