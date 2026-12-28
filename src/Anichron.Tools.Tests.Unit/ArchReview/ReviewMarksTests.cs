using Anichron.Tools.ArchReview;

namespace Anichron.Tools.Tests.Unit.ArchReview;

public sealed class ReviewMarksTests
{
    private static IReadOnlyList<ReviewMark> Marks(params string[] references) => ReviewMarks.Of(references.ToDictionary(name => name, name => $"at {name}"));

    [Fact]
    public void Marks_AreInTheOrderOfTheReviews_WhateverElseIsBesideThem()
        => Marks(
            "refs/arch-review/2026-12-09.10",
            "refs/arch-review/2026-12-09.2",
            "refs/arch-review/2026-12-10",
            "refs/arch-review/2026-11-28-2",
            "refs/arch-review/2026-12-09",
            "refs/arch-review/2026-11-28",
            "refs/arch-review/2026-13-01",
            "refs/arch-review/2026-12-09.x",
            "refs/arch-review/latest").Should().Equal(
            new ReviewMark("refs/arch-review/2026-11-28", "at refs/arch-review/2026-11-28", new DateOnly(2026, 11, 28), 1),
            new ReviewMark("refs/arch-review/2026-11-28-2", "at refs/arch-review/2026-11-28-2", new DateOnly(2026, 11, 28), 2),
            new ReviewMark("refs/arch-review/2026-12-09", "at refs/arch-review/2026-12-09", new DateOnly(2026, 12, 9), 1),
            new ReviewMark("refs/arch-review/2026-12-09.2", "at refs/arch-review/2026-12-09.2", new DateOnly(2026, 12, 9), 2),
            new ReviewMark("refs/arch-review/2026-12-09.10", "at refs/arch-review/2026-12-09.10", new DateOnly(2026, 12, 9), 10),
            new ReviewMark("refs/arch-review/2026-12-10", "at refs/arch-review/2026-12-10", new DateOnly(2026, 12, 10), 1));

    [Theory]
    [InlineData("refs/arch-review/2026-12-10", 1)]
    [InlineData("refs/arch-review/2026-12-10.2", 2, "refs/arch-review/2026-12-10")]
    [InlineData("refs/arch-review/2026-12-10.4", 4, "refs/arch-review/2026-12-10", "refs/arch-review/2026-12-10.3")]
    public void TheNextMark_IsTheDays_NumberedFromItsSecondReviewOn(string reference, int ofDay, params string[] today)
        => ReviewMarks.Next(Marks(["refs/arch-review/2026-12-09.7", .. today]), "abc", new DateOnly(2026, 12, 10))
            .Should().Be(new ReviewMark(reference, "abc", new DateOnly(2026, 12, 10), ofDay));
}
