using Anichron.Tools.Stryker;
using Anichron.Tools.Stryker.Runs;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class FileResultTests
{
    private static JsonObject Mutant(string status, params string[] coveredBy)
        => new() { ["id"] = "1", ["status"] = status, ["coveredBy"] = new JsonArray([.. coveredBy.Select(test => JsonValue.Create(test))]) };

    private static StrykerReport Report(params (string File, JsonObject[] Mutants)[] files)
        => new("report.json", new JsonObject
        {
            ["files"] = new JsonObject(files.Select(file => KeyValuePair.Create<string, JsonNode?>(
                file.File, new JsonObject { ["mutants"] = new JsonArray([.. file.Mutants]) }))),
        });

    [Fact]
    public void EachFile_CountsItsMutantsByWhatCameOfThem_AndTheTestsThatCoverThem()
    {
        var report = Report(
            ("App/Foo.cs", [Mutant("Killed", "a", "b"), Mutant("Killed", "a"), Mutant("Survived", "c"), Mutant("NoCoverage"), Mutant("Timeout", "a"), Mutant("RuntimeError", "b")]),
            ("App/Bar.cs", [Mutant("Killed", "a")]));

        FileResult.Of(report, file => $"src/{file}", (_, _) => true).Should().Equal(
            new FileResult("src/App/Foo.cs", Killed: 2, Survived: 1, Uncovered: 1, TimedOut: 1, Errored: 1, Tests: 6),
            new FileResult("src/App/Bar.cs", 1, 0, 0, 0, 0, 1));
    }

    [Fact]
    public void AFileWithNoMutantTheRunTested_IsLeftOut()
    {
        var report = Report(("App/Foo.cs", [Mutant("Ignored", "a"), Mutant("CompileError")]), ("App/Bar.cs", [Mutant("NoCoverage"), Mutant("Ignored", "a")]));

        FileResult.Of(report, file => file, (_, _) => true).Should().Equal(new FileResult("App/Bar.cs", 0, 0, 1, 0, 0, 0));
    }

    [Fact]
    public void APendingMutant_IsCounted_ButNotAsTested()
    {
        var result = FileResult.Of(Report(("App/Foo.cs", [Mutant("Ignored", "a"), Mutant("Pending", "a")])), file => file, (_, _) => true)
            .Should().ContainSingle().Which;

        result.Should().Be(new FileResult("App/Foo.cs", 0, 0, 0, 0, 0, 1, Pending: 1));
        result.Tested.Should().Be(0);
    }

    [Fact]
    public void AMutantTheRunDidNotTest_IsNotCounted()
    {
        var reused = Mutant("Survived", "a");
        reused["reused"] = true;

        FileResult.Of(Report(("a.ts", [Mutant("Killed", "a"), reused])), file => file, (file, mutant) => file == "a.ts" && mutant["reused"] is null)
            .Should().Equal(new FileResult("a.ts", 1, 0, 0, 0, 0, 1));
    }

    [Fact]
    public void AMutantWithNoListOfTests_CountsNone()
    {
        var mutant = Mutant("Killed");
        mutant.Remove("coveredBy");

        FileResult.Of(Report(("a.ts", [mutant])), file => file, (_, _) => true).Should().Equal(new FileResult("a.ts", 1, 0, 0, 0, 0, 0));
    }

    [Fact]
    public void TheTimesTheReportMeasures_AreSummedInSeconds()
    {
        var (first, second) = (Mutant("Killed", "a"), Mutant("Survived", "a"));
        first["duration"] = 1200.25;
        second["duration"] = 34.5;

        FileResult.Of(Report(("a.ts", [first, second, Mutant("NoCoverage")])), file => file, (_, _) => true)
            .Should().Equal(new FileResult("a.ts", 1, 1, 1, 0, 0, 2, Seconds: 1.235));
    }

    [Fact]
    public void TheTestedMutants_AreAllButTheUncovered()
        => new FileResult("a.ts", 1, 2, 4, 8, 16, 0).Tested.Should().Be(27);
}
