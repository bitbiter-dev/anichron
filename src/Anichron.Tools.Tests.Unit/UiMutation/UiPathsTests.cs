using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class UiPathsTests
{
    [Fact]
    public void TheUisPaths_AreUnderTheRoot()
    {
        var paths = new UiPaths("/repo");

        paths.Ui.Should().Be("/repo/src/Anichron.UI");
        paths.Config.Should().Be("/repo/src/Anichron.UI/stryker.config.json");
        paths.Reports.Should().Be("/repo/src/Anichron.UI/reports");
    }

    [Theory]
    [InlineData("src/Anichron.UI/src/a.ts", "src/a.ts")]
    [InlineData("src/Anichron.UIx/a.ts", "src/Anichron.UIx/a.ts")]
    [InlineData("README.md", "README.md")]
    public void APathInTheUi_IsMadeRelativeToIt(string path, string inUi) => UiPaths.InUi(path).Should().Be(inUi);
}
