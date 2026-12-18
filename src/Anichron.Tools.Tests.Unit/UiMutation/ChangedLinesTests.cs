using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class ChangedLinesTests
{
    private static string Diff(params string[] hunks)
        => $"diff --git a/five b/changed\nindex 1111111..2222222 100644\n--- a/five\n+++ b/changed\n{string.Concat(hunks.Select(hunk => $"{hunk}\n-old\n+new\n"))}";

    [Fact]
    public void AChangedLine_IsThatLine()
        => ChangedLines.Of(Diff("@@ -4 +4 @@ export const l3 = 3;")).Should().Equal(new LineRange(4, 4));

    [Fact]
    public void AnInsertion_TouchesTheLineItLandsOn()
        => ChangedLines.Of(Diff("@@ -2,0 +3 @@ export const l2 = 2;")).Should().Equal(new LineRange(3, 3));

    [Fact]
    public void AnInsertionAtTheTop_TouchesTheFirstLine()
        => ChangedLines.Of(Diff("@@ -0,0 +1 @@")).Should().Equal(new LineRange(1, 1));

    [Fact]
    public void ADeletion_AlsoTouchesTheLineItEndsOn()
        => ChangedLines.Of(Diff("@@ -3 +2,0 @@ export const l2 = 2;")).Should().Equal(new LineRange(3, 4));

    [Fact]
    public void ADeletionOfSeveralLines_TouchesThemAndTheLineAfter()
        => ChangedLines.Of(Diff("@@ -2,2 +1,0 @@ export const l1 = 1;")).Should().Equal(new LineRange(2, 4));

    [Fact]
    public void AReplacementOfSeveralLines_TouchesExactlyThem()
        => ChangedLines.Of(Diff("@@ -7,3 +7,5 @@")).Should().Equal(new LineRange(7, 9));

    [Fact]
    public void EachHunk_IsARange()
        => ChangedLines.Of(Diff("@@ -2,2 +1,0 @@ export const l1 = 1;", "@@ -5 +3 @@ export const l4 = 4;"))
            .Should().Equal(new LineRange(2, 4), new LineRange(5, 5));

    [Fact]
    public void NoDiff_TouchesNothing() => ChangedLines.Of("").Should().BeEmpty();

    [Fact]
    public void ALineThatOnlyLooksLikeAHunk_IsNotOne()
        => ChangedLines.Of("-@@ -1 +1 @@\n @@ -2 +2 @@\n@@x -3 +3 @@\n").Should().BeEmpty();

    [Fact]
    public void Whole_CoversEveryLine()
        => LineRange.Whole.Should().Be(new LineRange(0, int.MaxValue));
}
