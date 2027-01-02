using Anichron.Tools.Stryker;
using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class UndetectedTests
{
    private static StrykerReport Report(params (string File, JsonObject Mutant)[] mutants)
        => new("report.json", UiReports.Of("src/**/*.ts", mutants));

    [Theory]
    [InlineData("Survived", null, true)]
    [InlineData("NoCoverage", null, true)]
    [InlineData("RuntimeError", null, true)]
    [InlineData("Timeout", null, true)]
    [InlineData("Timeout", "Hit limit reached (302/300)", false)]
    [InlineData("Killed", null, false)]
    [InlineData("Ignored", null, false)]
    [InlineData("CompileError", null, false)]
    [InlineData("Pending", null, false)]
    public void AMutant_IsUndetectedByItsStatus(string status, string? reason, bool undetected)
        => Undetected.In(Report(UiReports.Mutant("src/a.ts", status, 4, reason))).Should().HaveCount(undetected ? 1 : 0);

    [Fact]
    public void TheNames_GiveEachMutantALineWithItsPlaceMutatorAndStatus()
        => Undetected.Names(Undetected.In(Report(
                UiReports.Mutant("src/a.ts", "Survived", 4), UiReports.Mutant("src/a.ts", "Killed", 5), UiReports.Mutant("src/b.ts", "Timeout", 7))))
            .Should().Be("  src/a.ts:4 BooleanLiteral: Survived\n  src/b.ts:7 BooleanLiteral: Timeout");

    [Fact]
    public void ACompleteReportWithAnUndetectedMutant_IsARedBaseline()
        => Undetected.IsRedBaseline(Report(UiReports.Mutant("src/a.ts", "Survived", 4), UiReports.Mutant("src/a.ts", "Killed", 5))).Should().BeTrue();

    [Fact]
    public void AReportWithNothingUndetected_IsNoRedBaseline()
        => Undetected.IsRedBaseline(Report(UiReports.Mutant("src/a.ts", "Killed", 5))).Should().BeFalse();

    [Fact]
    public void AReportWithAPendingMutant_IsNoRedBaseline()
        => Undetected.IsRedBaseline(Report(UiReports.Mutant("src/a.ts", "Survived", 4), UiReports.Mutant("src/a.ts", "Pending", 5))).Should().BeFalse();
}
