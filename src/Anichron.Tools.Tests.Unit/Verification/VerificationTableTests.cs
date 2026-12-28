using Anichron.Tools.Verification;

namespace Anichron.Tools.Tests.Unit.Verification;

public sealed class VerificationTableTests
{
    private const string table = """
        {
          "checks": [
            { "name": "lint", "command": ["pnpm", "lint"], "slot": "light", "calls": ["eslint"] },
            { "name": "docs", "command": ["scripts/docs-guard.sh"], "slot": "none", "calls": [] },
            { "name": "e2e", "command": ["pnpm", "e2e"], "slot": "heavy", "calls": ["playwright"] }
          ],
          "areas": [
            { "name": "ui", "paths": ["^ui/"], "checks": ["lint"], "mentions": ["e2e"] },
            { "name": "docs", "paths": ["\\.md$"], "checks": ["docs"] },
            { "name": "unchecked", "paths": ["^LICENSE$"], "checks": [] }
          ]
        }
        """;

    private static Selection Select(params string[] changed) => VerificationTable.Parse(table).Select(changed);

    [Fact]
    public void AChangedFile_SelectsItsAreasChecksAndMentions()
    {
        var selection = Select("ui/a.ts");

        selection.Checks.Select(check => check.Name).Should().Equal("lint");
        selection.Mentions.Should().Equal("e2e");
        selection.Unknown.Should().BeEmpty();
    }

    [Fact]
    public void AFileInTwoAreas_SelectsBothOnceInTheTablesOrder()
        => Select("ui/README.md", "ui/a.ts").Checks.Select(check => check.Name).Should().Equal("lint", "docs");

    [Fact]
    public void AFileKnownToNeedNoCheck_SelectsNothing()
    {
        var selection = Select("LICENSE");

        selection.Checks.Should().BeEmpty();
        selection.Unknown.Should().BeEmpty();
    }

    [Fact]
    public void AFileInNoArea_IsNamed() => Select("ui/a.ts", "new/file.bin").Unknown.Should().Equal("new/file.bin");

    [Fact]
    public void AnAreaWithAnUnknownCheck_IsRefused()
        => FluentActions.Invoking(() => VerificationTable.Parse(table.Replace("[\"docs\"]", "[\"dcos\"]", StringComparison.Ordinal)))
            .Should().Throw<ToolStopException>().WithMessage("scripts/verification.json: the area docs names dcos, which is no check");
}
