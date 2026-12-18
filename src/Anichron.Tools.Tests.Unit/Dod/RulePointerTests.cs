using Anichron.Tools.Dod;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class RulePointerTests
{
    private const string claude = """
        # CLAUDE.md

        Intro line.

        ```bash
        # not a heading
        **Testing** in a fence
        ```

        ## Testing

        **Unit or integration?**

        - Integration only for PostgreSQL.
        - Everything else is unit.

        **Shared test infrastructure** is `Anichron.Testing`:

        - **Time:** a `Timeline`.
          - No real-time waits.
        - **Logging:** `FakeLogger<T>`.

        **Architecture rules** live elsewhere.

        ### Mutation testing

        #### Surviving mutants: test first, exclude only when equivalent

        1. **Write a test.**
        5. **PostgreSQL-only code** gets a suppression.

        ## The UI (`src/Anichron.UI`)

        **Logic in `.ts`, views in `.tsx`.** Branching goes in `.ts`.

        **Tests.**

        - Seam 2 is the default.

        **Mutation:** StrykerJS.

        ## Architecture

        **Write ownership is split by domain.**

        - **The Worker is the only writer** of media.
        - **Work items** are inserted only through `IWorkQueue`.
        """;

    private static IReadOnlyList<string>? Resolve(string pointerName, string text = claude)
    {
        var source = RulePointer.Parse($"CLAUDE.md, {pointerName}").Should().ContainSingle().Which;
        return source.Resolve(text);
    }

    // Parsing

    [Fact]
    public void Sources_AreSplitOnSemicolons_AndBareAdrListsIntoOneEach()
    {
        var sources = RulePointer.Parse("""`docs/a.md`, "A"; ADR 0009, ADR 0016; CLAUDE.md, "B"; README.md""");

        sources.Select(s => (s.Path, s.Adr)).Should().Equal(
            ("docs/a.md", null), (null, "0009"), (null, "0016"), ("CLAUDE.md", null), ("README.md", null));
    }

    [Fact]
    public void ASemicolonInsideQuotes_DoesNotSplit()
        => RulePointer.Parse("""CLAUDE.md, "A; B" """).Should().ContainSingle().Which.Names
            .Should().ContainSingle().Which.Should().Equal("A; B");

    [Fact]
    public void Names_NestOnCommas_AndAreSiblingsOnAnd()
    {
        var source = RulePointer.Parse("""CLAUDE.md, "A", "B" and "C" item 5, "D" """).Should().ContainSingle().Which;

        source.Names.Should().HaveCount(3);
        source.Names[0].Should().Equal("A");
        source.Names[1].Should().Equal("B", "C");
        source.Names[2].Should().Equal("D");
    }

    [Fact]
    public void AnAndBeforeTheFirstName_StartsItsGroup()
        => RulePointer.Parse("README.md and \"A\"").Single().Names.Single().Should().Equal("A");

    [Fact]
    public void AQuotedCommaIsPartOfTheName()
        => RulePointer.Parse("""`docs/i.md`, "One item, step by step" """).Single().Names.Single()
            .Should().Equal("One item, step by step");

    [Theory]
    [InlineData("`docs/d.md` intro", "Intro")]
    [InlineData("`scripts/x.sh` header", "Header")]
    [InlineData("`tools/r.md`, the `checks.json` paragraph and its check-field list", "Whole")]
    [InlineData("ADR 0027", "Whole")]
    [InlineData("ADR 0013, \"Consequences\"", "Named")]
    public void ThePart_ComesFromWhatFollowsThePath(string rule, string part)
        => RulePointer.Parse(rule).Single().Part.Should().Be(Enum.Parse<RulePart>(part));

    [Theory]
    [InlineData("\"PR shape\" above")]
    [InlineData("the rule in the issue")]
    public void ASourceThatNamesNoFile_HasNoPath(string rule)
    {
        var source = RulePointer.Parse(rule).Single();

        source.Path.Should().BeNull();
        source.Adr.Should().BeNull();
        source.Resolve(claude).Should().BeNull();
    }

    // Resolving

    [Fact]
    public void AHeading_RunsToTheNextHeadingOfItsLevelOrAbove()
        => Resolve("\"Testing\"").Should().ContainSingle().Which
            .Should().StartWith("## Testing").And.Contain("#### Surviving mutants").And.NotContain("## The UI");

    [Fact]
    public void AHeadingPrefix_MatchesTheHeading()
        => Resolve("\"Surviving mutants\" item 5").Should().ContainSingle().Which
            .Should().StartWith("#### Surviving mutants").And.Contain("5. **PostgreSQL-only code**").And.NotContain("## The UI");

    [Fact]
    public void ALeadInParagraph_RunsToTheNextParagraphLeadIn_ListIncluded()
        => Resolve("\"Unit or integration?\"").Should().ContainSingle().Which
            .Should().Be("**Unit or integration?**\n\n- Integration only for PostgreSQL.\n- Everything else is unit.\n");

    [Fact]
    public void ANestedListLeadIn_RunsToItsNextSibling_SubItemsIncluded()
        => Resolve("\"Shared test infrastructure\", \"Time\"").Should().ContainSingle().Which
            .Should().Be("- **Time:** a `Timeline`.\n  - No real-time waits.");

    [Fact]
    public void ANestedName_IsLookedForOnlyInsideItsParent()
        => Resolve("\"Architecture\", \"Time\"").Should().BeNull();

    [Fact]
    public void Siblings_ResolveToASectionEach()
        => Resolve("\"Unit or integration?\" and \"Write ownership\"").Should().SatisfyRespectively(
            first => first.Should().StartWith("**Unit or integration?**"),
            second => second.Should().StartWith("**Write ownership is split by domain.**").And.Contain("**Work items**"));

    [Fact]
    public void TheFirstMatch_InTextOrder_Wins_AndFencesAreSkipped()
        => Resolve("\"Tests.\" (UI)").Should().ContainSingle().Which
            .Should().Be("**Tests.**\n\n- Seam 2 is the default.\n");

    [Fact]
    public void ALeadInWithCodeAndACommaInItsName_Resolves()
        => Resolve("\"Logic in `.ts`, views in `.tsx`\"").Should().ContainSingle().Which
            .Should().StartWith("**Logic in `.ts`, views in `.tsx`.**");

    [Fact]
    public void AHeadingWithAParenthetical_MatchesItsPrefix()
        => Resolve("\"The UI\"").Should().ContainSingle().Which.Should().StartWith("## The UI (`src/Anichron.UI`)");

    [Fact]
    public void ANameMatchingNothing_IsUnresolved() => Resolve("\"Nowhere\"").Should().BeNull();

    [Fact]
    public void ANameMatchingOnlyInAFence_IsUnresolved() => Resolve("\"not a heading\"").Should().BeNull();

    [Fact]
    public void TheLastSection_RunsToTheEndOfTheFile()
        => Resolve("\"Write ownership\", \"Work items\"").Should().ContainSingle().Which
            .Should().Be("- **Work items** are inserted only through `IWorkQueue`.");

    [Fact]
    public void TheWholeFile_IsItsText()
        => RulePointer.Parse("README.md").Single().Resolve("all of it").Should().Equal("all of it");

    [Fact]
    public void TheIntro_IsTheTextBeforeTheFirstSubheading()
        => RulePointer.Parse("`docs/d.md` intro").Single().Resolve("# Title\n\nWhy.\n\n## Entities\n\nRows.")
            .Should().Equal("# Title\n\nWhy.\n");

    [Fact]
    public void TheIntroOfAFileStartingWithASubheading_IsEmpty()
        => RulePointer.Parse("`docs/d.md` intro").Single().Resolve("## Entities\n\nRows.").Should().Equal("");

    [Fact]
    public void AHeaderToTheEnd_IsTheWholeFile()
        => RulePointer.Parse("`scripts/x.sh` header").Single().Resolve("# a\n# b").Should().Equal("# a\n# b");

    [Fact]
    public void ALeadInParagraph_KeepsThePlainParagraphsAfterIt()
        => Resolve("\"A:\"", "**A:** x\n\nplain\n\n**B:** y").Should().Equal("**A:** x\n\nplain\n");

    [Fact]
    public void AListLeadIn_KeepsItsCode()
        => Resolve("\"Time\"", "- **Time:** a\n```\ncode\n```\n- **Logging:** b").Should().Equal("- **Time:** a\n```\ncode\n```");

    [Fact]
    public void AListLeadIn_KeepsItsParagraphsAfterBlankLines()
        => Resolve("\"Time\"", "- **Time:** a\n\n\n  more\n- **Logging:** b").Should().Equal("- **Time:** a\n\n\n  more");

    [Fact]
    public void TheIntroOfAFileWithNoSubheading_IsTheWholeFile()
        => RulePointer.Parse("`docs/d.md` intro").Single().Resolve("# Title\n\nWhy.")
            .Should().Equal("# Title\n\nWhy.");

    [Fact]
    public void AScriptsHeader_IsItsLeadingCommentBlock_AfterTheShebang()
        => RulePointer.Parse("`scripts/x.sh` header").Single().Resolve("#!/usr/bin/env bash\n# Usage: x\n#\n# Exit 0.\nset -e\n# later")
            .Should().Equal("# Usage: x\n#\n# Exit 0.");

    [Fact]
    public void AHeaderWithoutAShebang_StartsOnTheFirstLine()
        => RulePointer.Parse("`scripts/x.sh` header").Single().Resolve("# Usage: x\nset -e")
            .Should().Equal("# Usage: x");

    [Fact]
    public void AFileWithNoHeader_IsUnresolved()
        => RulePointer.Parse("`scripts/x.sh` header").Single().Resolve("#!/usr/bin/env bash\nset -e").Should().BeNull();

    [Fact]
    public void CarriageReturns_AreIgnored()
        => Resolve("\"Mutation:\"", "**Mutation:** a\r\n\r\n**Other:** b\r\n").Should().Equal("**Mutation:** a\n");
}
