using Anichron.Tools.MutationRuns;

namespace Anichron.Tools.Tests.Unit.MutationRuns;

public sealed class TextTableTests
{
    [Fact]
    public void ATable_AlignsItsColumns_AndEndsWithAnEmptyLine()
        => TextTable.Of("Title", ["a", "long header", "c"], [["wide cell", "1", ""], ["x", "2", "last"]]).Should().Equal(
            "Title",
            "  a          long header  c",
            "  wide cell  1",
            "  x          2            last",
            "");

    [Fact]
    public void ATableWithNoRow_IsLeftOut() => TextTable.Of("Title", ["a"], []).Should().BeEmpty();
}
