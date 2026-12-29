using Anichron.Tools.Verification;

namespace Anichron.Tools.Tests.Unit.Verification;

public sealed class VerificationTableTests
{
    private const string table = /*lang=json,strict*/ """
        {
          "checks": [
            { "name": "lint", "command": ["pnpm", "lint"], "slot": "light", "calls": [["eslint"]] },
            { "name": "docs", "command": ["scripts/docs-guard.sh"], "slot": "none", "calls": [] },
            { "name": "schema", "command": ["scripts/derive.sh", "--check"], "after": "lint", "slot": "light", "calls": [] },
            { "name": "size", "command": ["scripts/size.sh"], "directory": "ui", "slot": "none", "calls": [] },
            { "name": "mutation", "command": ["scripts/mutate.sh"], "slot": "own", "calls": [] },
            { "name": "e2e", "command": ["pnpm", "e2e"], "slot": "heavy", "calls": [["playwright"]] }
          ],
          "areas": [
            { "name": "ui", "paths": ["^ui/"], "checks": ["lint"], "mentions": ["e2e"] },
            { "name": "docs", "paths": ["\\.md$"], "checks": ["docs"] },
            { "name": "unchecked", "paths": ["^LICENSE$", "^scripts/"], "checks": [] }
          ]
        }
        """;

    private static Selection Select(params string[] changed) => VerificationTable.Parse(table).Select(changed);

    [Fact]
    public void AChangedFile_SelectsItsAreasChecksAndMentions()
    {
        var selection = Select("ui/a.ts");

        selection.Checks.Select(check => check.Name).Should().Equal("lint");
        selection.Mentions.Select(check => check.Name).Should().Equal("e2e");
        selection.Unknown.Should().BeEmpty();
    }

    [Fact]
    public void AFileInTwoAreas_SelectsBothOnceInTheTablesOrder()
        => Select("ui/README.md", "ui/a.ts").Checks.Select(check => check.Name).Should().Equal("lint", "docs");

    [Fact]
    public void AChecksOwnScript_SelectsIt_WhateverElseChanged()
        => Select("scripts/docs-guard.sh", "LICENSE").Checks.Should().BeEquivalentTo([new Picked("docs", ["the script of docs"])]);

    [Fact]
    public void TheScriptOfACheckAfterAnother_SelectsBoth()
        => Select("scripts/derive.sh").Checks.Select(check => check.Name).Should().Equal("lint", "schema");

    [Theory]
    [InlineData("scripts/mutate.sh")]
    [InlineData("scripts/size.sh")]
    public void TheScriptOfACheckThatIsHeavyOrRunsElsewhere_SelectsNothing(string script)
        => Select(script).Checks.Should().BeEmpty();

    [Fact]
    public void ACheckAfterAnUnknownOne_IsRefused()
        => FluentActions.Invoking(() => VerificationTable.Parse(table.Replace("\"slot\": \"light\", \"calls\": [[", "\"slot\": \"light\", \"after\": \"biuld\", \"calls\": [[", StringComparison.Ordinal)))
            .Should().Throw<ToolStopException>().WithMessage("scripts/verification.json: the check lint names biuld, which is no check");

    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData(/*lang=json,strict*/ """{"checks":[]}""")]
    [InlineData(/*lang=json,strict*/ """{"checks":[],"areas":null}""")]
    [InlineData(/*lang=json,strict*/ """{"checks":[],"areas":[],"other":1}""")]
    [InlineData(/*lang=json,strict*/ """{"checks":[{"name":"lint","command":["eslint"],"calls":[]}],"areas":[]}""")]
    public void AFileThatIsNoTable_IsRefused(string text)
        => FluentActions.Invoking(() => VerificationTable.Parse(text)).Should().Throw<ToolStopException>().WithMessage("scripts/verification.json: ?*");

    [Fact]
    public void AnAreaWhosePathIsNoPattern_IsRefused()
        => FluentActions.Invoking(() => VerificationTable.Parse(table.Replace("^ui/", "^(ui/", StringComparison.Ordinal)))
            .Should().Throw<ToolStopException>().WithMessage("scripts/verification.json: *^(ui/*");

    [Fact]
    public void AFileKnownToNeedNoCheck_SelectsNothing()
    {
        var selection = Select("LICENSE");

        selection.Checks.Should().BeEmpty();
        selection.Unknown.Should().BeEmpty();
    }

    [Fact]
    public void AFileInNoArea_IsNamed() => Select("ui/a.ts", "new/file.bin").Unknown.Should().Equal("new/file.bin");

    [Theory]
    [InlineData("[\"docs\"]", "[\"dcos\"]", "the area docs names dcos")]
    [InlineData("[\"e2e\"]", "[\"e3e\"]", "the area ui names e3e")]
    public void AnAreaWithAnUnknownCheck_IsRefused(string names, string misspelt, string said)
        => FluentActions.Invoking(() => VerificationTable.Parse(table.Replace(names, misspelt, StringComparison.Ordinal)))
            .Should().Throw<ToolStopException>().WithMessage($"scripts/verification.json: {said}, which is no check");
}
