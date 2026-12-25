using Anichron.Tools.Stryker;
using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class WallClockTimeoutTests
{
    private static StrykerReport Report(params (string File, JsonObject Mutant)[] mutants)
        => new("report.json", UiReports.Of("src/**/*.ts", mutants));

    [Fact]
    public void ATimeoutWithNoReason_IsAWallClockTimeout()
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4)), _ => true)
            .Should().ContainSingle().Which.Name.Should().Be("src/a.ts:4:3");

    [Fact]
    public void ATimeoutWithAnEmptyReason_IsAWallClockTimeout()
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4, reason: "")), _ => true).Should().ContainSingle();

    [Fact]
    public void AHitLimitTimeout_IsAKill()
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4, reason: "Hit limit reached (302/300)")), _ => true)
            .Should().BeEmpty();

    [Fact]
    public void TheReasonTheInstalledStrykerJSGives_IsAKill()
    {
        var reason = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "UiMutation", "hit-limit.fixture.txt")).TrimEnd();

        WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4, reason: reason)), _ => true).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Timed out after 60000 ms")]
    [InlineData("the run hit limit reached (302/300)")]
    public void ATimeoutWithAnotherReason_IsAWallClockTimeout(string reason)
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4, reason: reason)), _ => true).Should().ContainSingle();

    [Theory]
    [InlineData("Killed")]
    [InlineData("Survived")]
    [InlineData("RuntimeError")]
    public void AnotherStatus_IsNoTimeout(string status)
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", status, 4)), _ => true).Should().BeEmpty();

    [Fact]
    public void OnlyTheOwnedFiles_AreTaken()
        => WallClockTimeout.In(
                Report(UiReports.Mutant("src/a.ts", "Timeout", 4), UiReports.Mutant("src/b.ts", "Timeout", 5), UiReports.Mutant("src/b.ts", "Timeout", 6)),
                file => file == "src/b.ts")
            .Select(timeout => timeout.Name).Should().Equal("src/b.ts:5:3", "src/b.ts:6:3");

    [Fact]
    public void TheSpan_IsTheLocationWithColumnsFromZero()
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4)), _ => true)
            .Should().ContainSingle().Which.Span.Should().Be("src/a.ts:4:2-4:8");

    [Theory]
    [InlineData("src/a.ts", 4, 3, 4, 9, true)]
    [InlineData("src/a.ts", 4, 4, 4, 8, true)]
    [InlineData("src/b.ts", 4, 3, 4, 9, false)]
    [InlineData("src/a.ts", 4, 2, 4, 9, false)]
    [InlineData("src/a.ts", 4, 3, 4, 10, false)]
    [InlineData("src/a.ts", 3, 5, 4, 9, false)]
    [InlineData("src/a.ts", 4, 3, 5, 1, false)]
    public void ItsSpan_CoversTheMutantsWithinIt(string file, int line, int column, int endLine, int endColumn, bool covered)
    {
        var mutant = UiReports.Mutant(file, "Killed", line).Mutant;
        mutant["location"] = new JsonObject
        {
            ["start"] = new JsonObject { ["line"] = line, ["column"] = column },
            ["end"] = new JsonObject { ["line"] = endLine, ["column"] = endColumn },
        };

        WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4)))
            .Should().ContainSingle().Which.Covers(file, mutant).Should().Be(covered);
    }

    [Fact]
    public void TheNames_AreSpaceSeparated()
        => WallClockTimeout.Names(WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4), UiReports.Mutant("src/a.ts", "Timeout", 7)), _ => true))
            .Should().Be("src/a.ts:4:3 src/a.ts:7:3");

    [Fact]
    public void WithNoOwner_EveryFileIsTaken()
        => WallClockTimeout.In(Report(UiReports.Mutant("src/a.ts", "Timeout", 4), UiReports.Mutant("src/b.ts", "Timeout", 5)))
            .Select(timeout => timeout.Name).Should().Equal("src/a.ts:4:3", "src/b.ts:5:3");
}
