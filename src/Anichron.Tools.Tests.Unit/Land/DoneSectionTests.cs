using Anichron.Tools.Land;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class DoneSectionTests
{
    private const string Header = "| Row | Verdict | Claim | Evidence |";
    private const string Rule = "|---|---|---|---|";
    private static readonly string Reviewed = Shas.Head0;

    private static string Section(params string[] lines) => string.Join('\n', ["## Done", "", .. lines]);

    private static string Table(params string[] rows) => string.Join('\n', [$"Reviewed at {Reviewed}.", "", Header, Rule, .. rows]);

    [Fact]
    public void ACleanTable_GivesTheReviewedSha()
        => DoneSection.Read(DoneBody(Reviewed, "| pr-shape | DONE | done | shown |"))
            .Should().Be(new DoneSection(Reviewed, null));

    [Fact]
    public void ABodyWithNoDoneSection_IsRefused()
        => DoneSection.Read("Closes #9.\n\n## Summary\n\nWhat it does.\n")
            .Should().Be(new DoneSection(null, "its body has no ## Done section"));

    [Theory]
    [InlineData("## Doner")]
    [InlineData("x## Done")]
    [InlineData("## done")]
    public void AnotherHeading_IsNoDoneSection(string heading)
        => DoneSection.Read($"{heading}\n\nReviewed at {Reviewed}.\n\n{Header}\n{Rule}\n| a | DONE | b | c |")
            .Refusal.Should().Be("its body has no ## Done section");

    [Fact]
    public void AHeadingWithTrailingSpace_IsTheDoneSection()
        => DoneSection.Read($"## Done  \n{Table("| a | DONE | b | c |")}").Reviewed.Should().Be(Reviewed);

    [Fact]
    public void ADoneSectionWithNothingInIt_HasNoReviewedLine()
        => DoneSection.Read("## Done\n## Notes\n")
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Theory]
    [InlineData("Reviewed at {0}")]
    [InlineData("Reviewed at {0}x.")]
    [InlineData("Reviewed {0}.")]
    [InlineData(" Reviewed at {0}.")]
    [InlineData("Reviewed at {0}. late")]
    public void AMalformedReviewedLine_IsRefused(string line)
        => DoneSection.Read(Section(string.Format(System.Globalization.CultureInfo.InvariantCulture, line, Reviewed), Header, Rule, "| a | DONE | b | c |"))
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Theory]
    [InlineData("0123456789abcdef0123")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567")]
    [InlineData("0123456789abcdef0123456789abcdef012345678")]
    [InlineData("0123456789abcdeg0123456789abcdef01234567")]
    public void AShaThatIsNotFullLowercaseHex_IsRefused(string sha)
        => DoneSection.Read(Section($"Reviewed at {sha}.", Header, Rule, "| a | DONE | b | c |"))
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Fact]
    public void TheFirstReviewedLine_IsTheReviewedSha()
        => DoneSection.Read(Section($"Reviewed at {Reviewed}.  ", $"Reviewed at {Shas.Of(2)}.", Header, Rule, "| a | DONE | b | c |"))
            .Reviewed.Should().Be(Reviewed);

    public static TheoryData<string> TablesWithNoRows { get; } =
    [
        Section($"Reviewed at {Reviewed}.", "All rows done."),
        Section($"Reviewed at {Reviewed}.", "| Row | Claim | Verdict | Evidence |", Rule, "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", Header, Rule),
        Section($"Reviewed at {Reviewed}.", Header),
        Section($"Reviewed at {Reviewed}.", Header, "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", Header, Rule, "", "| a | MISSING | b | c |"),
        Section($"Reviewed at {Reviewed}.", $"x{Header}", Rule, "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", $"{Header} x", Rule, "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", Header, "x|---|", "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", Header, "|---| x", "| a | DONE | b | c |"),
        Section($"Reviewed at {Reviewed}.", Header, "|", "| a | DONE | b | c |"),
    ];

    [Theory]
    [MemberData(nameof(TablesWithNoRows))]
    public void ASectionWithNoVerdictTable_IsRefused(string body)
        => DoneSection.Read(body).Refusal
            .Should().Be("## Done has no verdict table: the header | Row | Verdict | Claim | Evidence | and a row");

    [Fact]
    public void AHeaderAndRuleWithTrailingSpace_StillStartTheTable()
        => DoneSection.Read(Section($"Reviewed at {Reviewed}.", $"{Header}  ", "|:--|--:| -- |  ", "| a | MISSING | b | c |"))
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Theory]
    [InlineData("| adr-0005-row | MISSING | — | src/A.cs:4 |", "adr-0005-row", "MISSING")]
    [InlineData("| ui-hands-on-checks | WAIVER REJECTED | n/a because it is a refactor | x |", "ui-hands-on-checks", "WAIVER REJECTED")]
    [InlineData("| pr-shape |  | done | shown |", "pr-shape", "")]
    [InlineData("| pr-shape", "pr-shape", "")]
    [InlineData("|", "", "")]
    [InlineData("|\tpr-shape\t| done |", "pr-shape", "done")]
    public void ARowThatIsNotDone_IsRefusedNamingIt(string row, string id, string verdict)
        => DoneSection.Read(Section(Table("| first | DONE | a | b |", row, "| last | DONE | a | b |")))
            .Should().Be(new DoneSection(null, $"## Done row {id} reads '{verdict}', not DONE"));

    [Fact]
    public void TheTable_EndsAtTheFirstLineThatIsNoRow()
        => DoneSection.Read(Section(Table("| a | DONE | b | c |", "after", "| b | MISSING | c | d |")))
            .Reviewed.Should().Be(Reviewed);

    [Fact]
    public void TheSection_EndsAtTheNextHeading()
        => DoneSection.Read(DoneBody(Reviewed, "| a | DONE | b | c |") + "\n## Done\n\n| z | MISSING | b | c |\n")
            .Reviewed.Should().Be(Reviewed);

    [Fact]
    public void TheSection_AfterAnotherHeadingIsRead()
        => DoneSection.Read($"## Summary\n\ntext\n\n{Section(Table("| a | DONE | b | c |"))}")
            .Reviewed.Should().Be(Reviewed);

    [Fact]
    public void ACleanTableWithCrlfLineEndsAndAMissingOrPipeInItsText_IsDone()
        => DoneSection.Read(
                DoneBody(Reviewed, "| ui-hands-on-checks | DONE | n/a because MISSING from the diff | no file under src/Anichron.UI/ (a \\| b) |")
                    .Replace("\n", "\r\n", StringComparison.Ordinal))
            .Reviewed.Should().Be(Reviewed);

    [Fact]
    public void ARowARulingTurnedIntoDone_IsDone()
        => DoneSection.Read(DoneBody(
                Reviewed,
                "| pr-shape | DONE | done | shown |\n| ui-hands-on-checks | DONE | n/a because it only moves a style | ## Ruling https://github.com/o/r/pull/7#issuecomment-1 |"))
            .Reviewed.Should().Be(Reviewed);

    [Theory]
    [InlineData("```markdown")]
    [InlineData("  ```")]
    [InlineData("\t```")]
    public void ADoneBlockShownInACodeFence_IsNotTheVerdict(string fence)
        => DoneSection.Read(
                $"## Summary\n\n{fence}\n{DoneBody(Shas.Of(9), "| pr-shape | MISSING | — | none |")}```\n\n{DoneBody(Reviewed, "| pr-shape | DONE | done | shown |")}")
            .Should().Be(new DoneSection(Reviewed, null));

    [Fact]
    public void AFenceMarkAfterText_IsNoFence()
        => DoneSection.Read($"text ```\n{Section(Table("| a | DONE | b | c |"))}").Reviewed.Should().Be(Reviewed);

    [Fact]
    public void ADoneSectionInsideAnUnclosedFence_IsNotRead()
        => DoneSection.Read($"```\n{Section(Table("| a | DONE | b | c |"))}").Refusal
            .Should().Be("its body has no ## Done section");

    [Fact]
    public void AFenceInsideTheTable_IsSkipped()
        => DoneSection.Read(Section($"Reviewed at {Reviewed}.", Header, Rule, "```", "```", "| a | MISSING | b | c |"))
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Fact]
    public void ATableRightUnderTheHeading_IsRead()
        => DoneSection.Read($"## Done\n{Header}\n{Rule}\n| a | MISSING | b | c |\n\nReviewed at {Reviewed}.")
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Fact]
    public void AReviewedLineUnderTheNextHeading_IsNotTheSections()
        => DoneSection.Read($"## Done\n\n{Header}\n{Rule}\n| a | DONE | b | c |\n\n## Notes\n\nReviewed at {Reviewed}.")
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");
}
