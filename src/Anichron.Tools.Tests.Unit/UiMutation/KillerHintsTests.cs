using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class KillerHintsTests
{
    private static JsonObject Fixture()
        => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "UiMutation", "killer-first.fixture.json")))!.AsObject();

    private static JsonObject Mutant(string id, string status, int line, params string[] killedBy) => new()
    {
        ["id"] = id,
        ["mutatorName"] = "BooleanLiteral",
        ["replacement"] = "false",
        ["status"] = status,
        ["killedBy"] = new JsonArray([.. killedBy.Select(test => JsonValue.Create(test))]),
        ["location"] = new JsonObject
        {
            ["start"] = new JsonObject { ["line"] = line, ["column"] = 3 },
            ["end"] = new JsonObject { ["line"] = line, ["column"] = 9 },
        },
    };

    private static JsonObject Report(params JsonObject[] mutants) => new()
    {
        ["files"] = new JsonObject { ["src/shared/a.ts"] = new JsonObject { ["mutants"] = new JsonArray([.. mutants]) } },
        ["testFiles"] = new JsonObject
        {
            ["src/shared/a.test.ts"] = new JsonObject
            {
                ["tests"] = new JsonArray(
                    new JsonObject { ["id"] = "7", ["name"] = "a > keeps it" },
                    new JsonObject { ["id"] = "8", ["name"] = "a > drops it" }),
            },
        },
    };

    [Fact]
    public void TheCapturedBaselineMutant_HintsTheKeyStrykerPassedItsRunner()
    {
        var fixture = Fixture();

        var hints = KillerHints.Of(fixture["baseline"]!.AsObject());

        JsonNode.DeepEquals(hints.Should().ContainSingle().Subject.ToJson(), fixture["hint"]).Should().BeTrue();
    }

    [Fact]
    public void AKilledMutant_HintsItsFirstKiller_ByTestFileAndFullName()
    {
        var hint = KillerHints.Of(Report(Mutant("1", "Killed", 4, "8", "7"))).Should().ContainSingle().Subject;

        JsonNode.DeepEquals(hint.ToJson(), JsonNode.Parse(
            /*lang=json,strict*/ """{"file":"src/shared/a.ts","start":{"line":3,"column":2},"end":{"line":3,"column":8},"mutatorName":"BooleanLiteral","replacement":"false","killer":"src/shared/a.test.ts#a > drops it"}"""))
            .Should().BeTrue();
    }

    [Fact]
    public void AMutantWithoutAReplacement_HintsAnEmptyOne()
    {
        var mutant = Mutant("1", "Killed", 4, "7");
        mutant.Remove("replacement");

        KillerHints.Of(Report(mutant)).Should().ContainSingle().Which.Replacement.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Survived")]
    [InlineData("Timeout")]
    [InlineData("NoCoverage")]
    public void AMutantNotKilled_HasNoHint(string status)
        => KillerHints.Of(Report(Mutant("1", status, 4, "7"))).Should().BeEmpty();

    [Fact]
    public void AKilledMutant_WithNoKillerOrAKillerTheBaselineDoesNotName_HasNoHint()
    {
        var withoutKilledBy = Mutant("2", "Killed", 5);
        withoutKilledBy.Remove("killedBy");

        KillerHints.Of(Report(Mutant("1", "Killed", 4), withoutKilledBy, Mutant("3", "Killed", 6, "99"))).Should().BeEmpty();
    }

    [Fact]
    public void AReportWithoutTestFiles_HasNoHints()
    {
        var report = Report(Mutant("1", "Killed", 4, "7"));
        report.Remove("testFiles");

        KillerHints.Of(report).Should().BeEmpty();
    }
}
