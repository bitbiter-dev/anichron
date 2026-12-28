using Anichron.Tools.Done;
using Anichron.Tools.Tests.Unit.Land;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit.Done;

public sealed class DoneBlockTests
{
    private const string Header = "| Row | Verdict | Claim | Evidence |";
    private const string Rule = "|---|---|---|---|";
    private static readonly string Reviewed = Shas.Head0;

    /// <summary>What land reads of <paramref name="body"/>: the reviewed sha when every row is DONE, else why not.</summary>
    /// <param name="body">A PR body.</param>
    private static Verdict Gate(string body)
    {
        var block = DoneBlock.Read(body);
        var refusal = DoneBlock.Refusal(block);
        return new Verdict(refusal is null ? block!.Reviewed : null, refusal);
    }

    private static string Section(params string[] lines) => string.Join('\n', ["## Done", "", .. lines]);

    private static string Table(params string[] rows) => string.Join('\n', [$"Reviewed at {Reviewed}.", "", Header, Rule, .. rows]);

    [Fact]
    public void ACleanTable_GivesTheReviewedSha()
        => Gate(DoneBody(Reviewed, "| pr-shape | DONE | done | shown |"))
            .Should().Be(new Verdict(Reviewed, null));

    [Fact]
    public void ABodyWithNoDoneSection_IsRefused()
        => Gate("Closes #9.\n\n## Summary\n\nWhat it does.\n")
            .Should().Be(new Verdict(null, "its body has no ## Done section"));

    [Theory]
    [InlineData("## Doner")]
    [InlineData("x## Done")]
    [InlineData("## done")]
    public void AnotherHeading_IsNoDoneSection(string heading)
        => Gate($"{heading}\n\nReviewed at {Reviewed}.\n\n{Header}\n{Rule}\n| a | DONE | b | c |")
            .Refusal.Should().Be("its body has no ## Done section");

    [Fact]
    public void AHeadingWithTrailingSpace_IsTheDoneSection()
        => Gate($"## Done  \n{Table("| a | DONE | b | c |")}").Sha.Should().Be(Reviewed);

    [Fact]
    public void ADoneSectionWithNothingInIt_HasNoReviewedLine()
        => Gate("## Done\n## Notes\n")
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Theory]
    [InlineData("Reviewed at {0}")]
    [InlineData("Reviewed at {0}x.")]
    [InlineData("Reviewed {0}.")]
    [InlineData(" Reviewed at {0}.")]
    [InlineData("Reviewed at {0}. late")]
    public void AMalformedReviewedLine_IsRefused(string line)
        => Gate(Section(string.Format(System.Globalization.CultureInfo.InvariantCulture, line, Reviewed), Header, Rule, "| a | DONE | b | c |"))
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Theory]
    [InlineData("0123456789abcdef0123")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567")]
    [InlineData("0123456789abcdef0123456789abcdef012345678")]
    [InlineData("0123456789abcdeg0123456789abcdef01234567")]
    public void AShaThatIsNotFullLowercaseHex_IsRefused(string sha)
        => Gate(Section($"Reviewed at {sha}.", Header, Rule, "| a | DONE | b | c |"))
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Fact]
    public void TheFirstReviewedLine_IsTheReviewedSha()
        => Gate(Section($"Reviewed at {Reviewed}.  ", $"Reviewed at {Shas.Of(2)}.", Header, Rule, "| a | DONE | b | c |"))
            .Sha.Should().Be(Reviewed);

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
        => Gate(body).Refusal
            .Should().Be("## Done has no verdict table: the header | Row | Verdict | Claim | Evidence | and a row");

    [Fact]
    public void AHeaderAndRuleWithTrailingSpace_StillStartTheTable()
        => Gate(Section($"Reviewed at {Reviewed}.", $"{Header}  ", "|:--|--:| -- |  ", "| a | MISSING | b | c |"))
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Theory]
    [InlineData("| adr-0005-row | MISSING | — | src/A.cs:4 |", "adr-0005-row", "MISSING")]
    [InlineData("| ui-behaviour-covered | WAIVER REJECTED | n/a because it is a refactor | x |", "ui-behaviour-covered", "WAIVER REJECTED")]
    [InlineData("| pr-shape |  | done | shown |", "pr-shape", "")]
    [InlineData("| pr-shape", "pr-shape", "")]
    [InlineData("|", "", "")]
    [InlineData("|\tpr-shape\t| done |", "pr-shape", "done")]
    public void ARowThatIsNotDone_IsRefusedNamingIt(string row, string id, string verdict)
        => Gate(Section(Table("| first | DONE | a | b |", row, "| last | DONE | a | b |")))
            .Should().Be(new Verdict(null, $"## Done row {id} reads '{verdict}', not DONE"));

    [Fact]
    public void TheTable_EndsAtTheFirstLineThatIsNoRow()
        => Gate(Section(Table("| a | DONE | b | c |", "after", "| b | MISSING | c | d |")))
            .Sha.Should().Be(Reviewed);

    [Fact]
    public void TheSection_EndsAtTheNextHeading()
        => Gate(DoneBody(Reviewed, "| a | DONE | b | c |") + "\n## Done\n\n| z | MISSING | b | c |\n")
            .Sha.Should().Be(Reviewed);

    [Fact]
    public void TheSection_AfterAnotherHeadingIsRead()
        => Gate($"## Summary\n\ntext\n\n{Section(Table("| a | DONE | b | c |"))}")
            .Sha.Should().Be(Reviewed);

    [Fact]
    public void ACleanTableWithCrlfLineEndsAndAMissingOrPipeInItsText_IsDone()
        => Gate(
                DoneBody(Reviewed, "| ui-behaviour-covered | DONE | n/a because MISSING from the diff | no file under src/Anichron.UI/ (a \\| b) |")
                    .Replace("\n", "\r\n", StringComparison.Ordinal))
            .Sha.Should().Be(Reviewed);

    [Fact]
    public void ARowARulingTurnedIntoDone_IsDone()
        => Gate(DoneBody(
                Reviewed,
                "| pr-shape | DONE | done | shown |\n| ui-behaviour-covered | DONE | n/a because it only moves a style | ## Ruling https://github.com/o/r/pull/7#issuecomment-1 |"))
            .Sha.Should().Be(Reviewed);

    [Theory]
    [InlineData("```markdown")]
    [InlineData("  ```")]
    [InlineData("\t```")]
    public void ADoneBlockShownInACodeFence_IsNotTheVerdict(string fence)
        => Gate(
                $"## Summary\n\n{fence}\n{DoneBody(Shas.Of(9), "| pr-shape | MISSING | — | none |")}```\n\n{DoneBody(Reviewed, "| pr-shape | DONE | done | shown |")}")
            .Should().Be(new Verdict(Reviewed, null));

    [Fact]
    public void AFenceMarkAfterText_IsNoFence()
        => Gate($"text ```\n{Section(Table("| a | DONE | b | c |"))}").Sha.Should().Be(Reviewed);

    [Fact]
    public void ADoneSectionInsideAnUnclosedFence_IsNotRead()
        => Gate($"```\n{Section(Table("| a | DONE | b | c |"))}").Refusal
            .Should().Be("its body has no ## Done section");

    [Fact]
    public void AFenceInsideTheTable_IsSkipped()
        => Gate(Section($"Reviewed at {Reviewed}.", Header, Rule, "```", "```", "| a | MISSING | b | c |"))
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Fact]
    public void ATableRightUnderTheHeading_IsRead()
        => Gate($"## Done\n{Header}\n{Rule}\n| a | MISSING | b | c |\n\nReviewed at {Reviewed}.")
            .Refusal.Should().Be("## Done row a reads 'MISSING', not DONE");

    [Fact]
    public void AReviewedLineUnderTheNextHeading_IsNotTheSections()
        => Gate($"## Done\n\n{Header}\n{Rule}\n| a | DONE | b | c |\n\n## Notes\n\nReviewed at {Reviewed}.")
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Fact]
    public void ABodyDodWrites_AndAHandEditedOneWithSpacedRules_ReadTheSameToLandAndDod()
    {
        DoneRow[] rows = [new("pr-shape", "DONE", "done", "shown"), new("first-caller", "MISSING", "—", "a \\| b")];
        var written = $"Closes #9.\n\n## Summary\n\nWhat.\n\n{new DoneBlock(Reviewed, rows).Render()}\n\n## Notes\n";
        var handEdited = Section(
            $"Reviewed at {Reviewed}.", "", Header, "| --- | :--- | ---: | --- |", "|pr-shape|DONE|done|shown|", "| first-caller | MISSING | — | a \\| b |");

        foreach (var body in new[] { written, handEdited })
        {
            DoneBlock.Read(body)!.Rows.Should().Equal(rows);
            DoneBlock.Read(body)!.Reviewed.Should().Be(Reviewed);
            Gate(body).Should().Be(new Verdict(null, "## Done row first-caller reads 'MISSING', not DONE"));
            Gate(DoneBlock.Replace(body, [rows[0], rows[1] with { Verdict = "DONE" }])).Should().Be(new Verdict(Reviewed, null));
        }
    }

    [Fact]
    public void ARowShortOfCells_ReadsTheMissingOnesAsEmpty()
        => DoneBlock.Read(Section(Table("| pr-shape | DONE")))!.Rows.Should().Equal(new DoneRow("pr-shape", "DONE", "", ""));

    [Fact]
    public void AReviewedLineInAFence_IsNotRead()
        => Gate(Section("```", $"Reviewed at {Reviewed}.", "```", Header, Rule, "| a | DONE | b | c |"))
            .Refusal.Should().Be("## Done has no 'Reviewed at <sha>.' line with the full sha");

    [Fact]
    public void Replace_PutsTheRowsUnderTheRule_AndKeepsAFenceBetweenTheOldRows()
        => DoneBlock.Replace(
                Section(Table("| a | MISSING | b | c |", "```", "| shown |", "```", "| z | MISSING | b | c |", "", "after")),
                [new DoneRow("a", "DONE", "b", "c")])
            .Should().Be(Section(Table("| a | DONE | b | c |", "```", "| shown |", "```", "", "after")));

    [Fact]
    public void Render_IsTheBlockTheReviewerReturns()
        => new DoneBlock(Reviewed, [new DoneRow("a", "", "—", "")]).Render()
            .Should().Be($"## Done\n\nReviewed at {Reviewed}.\n\n{Header}\n{Rule}\n| a |  | — |  |");

    private sealed record Verdict(string? Sha, string? Refusal);
}
