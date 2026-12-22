using Anichron.Tools.Done;

namespace Anichron.Tools.Tests.Unit.Done;

public sealed class MarkdownTests
{
    [Fact]
    public void Code_IsEachFenceLineAndWhatItHolds()
        => Markdown.InCode(["text", "```sh", "## held", "  ```", "after", " ```", "open"])
            .Should().Equal(false, true, true, true, false, true, true);

    [Fact]
    public void NoLines_HoldNoCode() => Markdown.InCode([]).Should().BeEmpty();
}
