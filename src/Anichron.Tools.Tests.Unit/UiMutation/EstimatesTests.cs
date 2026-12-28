using Anichron.Tools.Stryker;
using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class EstimatesTests
{
    [Theory]
    [InlineData(75, 100, true)]
    [InlineData(74, 100, false)]
    [InlineData(125, 100, true)]
    [InlineData(126, 100, false)]
    [InlineData(100, 100, true)]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(2, 3, false)]
    [InlineData(4, 3, false)]
    [InlineData(5, 4, true)]
    [InlineData(3, 4, true)]
    public void AnEstimate_IsNearWithinAQuarterOfTheReTests(int estimate, int reTested, bool near)
        => Estimates.IsNear(estimate, reTested).Should().Be(near);

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<LineRange>> NoLines = new Dictionary<string, IReadOnlyList<LineRange>>();

    /// <summary>
    /// A baseline whose src/a.ts has 10 mutants on line 2 killed by test 0 and covered by 1, 20 on line 4 killed by 1,
    /// and 3 spanning lines 1 to 5 killed by 2; src/b.ts 4 static mutants killed by 0, 6 timed out under 2, and 2 ignored.
    /// Tests 0 and 1 start on lines 3 and 8 of a.test.ts, 2 on line 5 of other.test.ts.
    /// </summary>
    private static JsonObject Baseline()
    {
        var a = new JsonArray();
        Add(a, 10, line: 2, killedBy: "0", coveredBy: ["0", "1"]);
        Add(a, 20, line: 4, killedBy: "1");
        Add(a, 3, line: 1, end: 5, killedBy: "2");
        var b = new JsonArray();
        Add(b, 4, line: 1, killedBy: "0", isStatic: true);
        Add(b, 6, line: 3, status: "Timeout", coveredBy: ["2"]);
        Add(b, 2, line: 3, status: "Ignored");
        return new JsonObject
        {
            ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = a }, ["src/b.ts"] = new JsonObject { ["mutants"] = b } },
            ["testFiles"] = new JsonObject
            {
                ["src/a.test.ts"] = new JsonObject { ["tests"] = new JsonArray(Test("0", 3), Test("1", 8)) },
                ["src/other.test.ts"] = new JsonObject { ["tests"] = new JsonArray(Test("2", 5)) },
            },
        };
    }

    private static JsonObject Test(string id, int? line = null)
    {
        var test = new JsonObject { ["id"] = id, ["name"] = $"test {id}" };
        if (line is not null)
            test["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = line, ["column"] = 3 } };
        return test;
    }

    private static void Add(
        JsonArray mutants, int count, int line, int? end = null, string status = "Killed", string? killedBy = null, string[]? coveredBy = null, bool isStatic = false)
    {
        for (var i = 0; i < count; i++)
        {
            var mutant = new JsonObject
            {
                ["id"] = $"{mutants.Count}",
                ["status"] = status,
                ["static"] = isStatic,
                ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = line }, ["end"] = new JsonObject { ["line"] = end ?? line } },
            };
            if (coveredBy is not null)
                mutant["coveredBy"] = new JsonArray([.. coveredBy.Select(test => JsonValue.Create(test))]);
            if (killedBy is not null)
                mutant["killedBy"] = new JsonArray(killedBy);
            mutants.Add(mutant);
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<LineRange>> Lines(string path, params LineRange[] ranges)
        => new Dictionary<string, IReadOnlyList<LineRange>> { [path] = ranges };

    private static IReadOnlyList<FileEstimate> OfTests(string path, params LineRange[] ranges)
        => Estimates.Of(Baseline(), ["src/a.ts", "src/b.ts"], NoLines, Lines(path, ranges));

    [Fact]
    public void AChangedLine_ReTestsTheMutantsOnIt()
        => Estimates.Of(Baseline(), ["src/a.ts"], Lines("src/a.ts", new LineRange(4, 4)), NoLines)
            .Should().Equal(new FileEstimate("src/a.ts", 23, 46));

    [Fact]
    public void ARangeTouchingAMutantsEnds_ReTestsIt()
        => Estimates.Of(Baseline(), ["src/a.ts"], Lines("src/a.ts", new LineRange(5, 7)), NoLines).Should().Equal(new FileEstimate("src/a.ts", 3, 6));

    [Fact]
    public void ARangeBeforeAMutant_ReTestsNoneOfIt()
        => Estimates.Of(Baseline(), ["src/a.ts"], Lines("src/a.ts", new LineRange(6, 6)), NoLines).Should().BeEmpty();

    [Fact]
    public void NothingChanged_ReTestsNothing()
        => Estimates.Of(Baseline(), ["src/a.ts", "src/b.ts"], NoLines, NoLines).Should().BeEmpty();

    [Fact]
    public void AnIgnoredMutant_IsNeverReTested()
        => Estimates.Of(Baseline(), ["src/b.ts"], Lines("src/b.ts", LineRange.Whole), NoLines).Should().Equal(new FileEstimate("src/b.ts", 10, 20));

    [Fact]
    public void AChangedTest_ReTestsWhatItKilledButNotWhatItOnlyCovered()
        => OfTests("src/a.test.ts", new LineRange(9, 9)).Should().Equal(new FileEstimate("src/a.ts", 20, 40));

    [Fact]
    public void AChangedTest_ReTestsTheStaticMutantsItKilledAndNoOthers()
        => OfTests("src/a.test.ts", new LineRange(3, 3)).Should().Equal(new FileEstimate("src/a.ts", 10, 20), new FileEstimate("src/b.ts", 4, 8));

    [Fact]
    public void AChangedTest_ReTestsWhatItCoveredWhenNothingKilledIt()
        => OfTests("src/other.test.ts", new LineRange(6, 6)).Should().Equal(new FileEstimate("src/a.ts", 3, 6), new FileEstimate("src/b.ts", 6, 12));

    [Fact]
    public void ATest_RunsToTheNextTestsStartLine()
        => OfTests("src/a.test.ts", new LineRange(8, 8)).Should().Equal(new FileEstimate("src/a.ts", 30, 60), new FileEstimate("src/b.ts", 4, 8));

    [Fact]
    public void ATestBeforeAnother_EndsAtItsStart()
        => OfTests("src/a.test.ts", new LineRange(7, 7)).Should().Equal(new FileEstimate("src/a.ts", 10, 20), new FileEstimate("src/b.ts", 4, 8));

    [Fact]
    public void TheLastTest_RunsToTheEndOfItsFile()
        => OfTests("src/a.test.ts", new LineRange(9000, 9000)).Should().Equal(new FileEstimate("src/a.ts", 20, 40));

    [Fact]
    public void ALineAboveEveryTest_ChangesNoTest()
        => OfTests("src/a.test.ts", new LineRange(1, 2)).Should().BeEmpty();

    [Fact]
    public void ATestWithoutALocation_SpansItsWholeFile()
    {
        var baseline = Baseline();
        baseline["testFiles"]!["src/other.test.ts"]!["tests"] = new JsonArray(Test("2"));

        Estimates.Of(baseline, ["src/a.ts"], NoLines, Lines("src/other.test.ts", new LineRange(1, 1))).Should().Equal(new FileEstimate("src/a.ts", 3, 6));
    }

    [Fact]
    public void TestsStartingOnOneLine_BothRunToTheNextStart()
    {
        var baseline = Baseline();
        baseline["testFiles"]!["src/a.test.ts"]!["tests"] = new JsonArray(Test("0", 3), Test("1", 3), Test("3", 6));

        Estimates.Of(baseline, ["src/a.ts"], NoLines, Lines("src/a.test.ts", new LineRange(5, 5))).Should().Equal(new FileEstimate("src/a.ts", 30, 60));
    }

    [Fact]
    public void AKilledMutant_IsReusedWhileOneOfItsKillersIsUnchanged()
    {
        var baseline = Baseline();
        foreach (var mutant in baseline["files"]!["src/a.ts"]!["mutants"]!.AsArray())
            mutant!["killedBy"] = new JsonArray("1", "2");

        Estimates.Of(baseline, ["src/a.ts"], NoLines, Lines("src/a.test.ts", new LineRange(9, 9))).Should().BeEmpty();
        Estimates.Of(baseline, ["src/a.ts"], NoLines, new Dictionary<string, IReadOnlyList<LineRange>>
        {
            ["src/a.test.ts"] = [new LineRange(9, 9)],
            ["src/other.test.ts"] = [new LineRange(5, 5)],
        }).Should().Equal(new FileEstimate("src/a.ts", 33, 66));
    }

    [Fact]
    public void AKilledMutantWhoseKillersAreUnknown_IsReTested()
    {
        var baseline = Baseline();
        baseline["files"]!["src/a.ts"]!["mutants"]![0]!["killedBy"] = new JsonArray("9");
        baseline["files"]!["src/a.ts"]!["mutants"]![1]!.AsObject().Remove("killedBy");

        Estimates.Of(baseline, ["src/a.ts"], NoLines, NoLines).Should().Equal(new FileEstimate("src/a.ts", 2, 4));
    }

    [Fact]
    public void AMutantWithoutAStatus_IsReTestedWhenATestItsKillersOrCoverersNameChanged()
    {
        var baseline = Baseline();
        foreach (var mutant in baseline["files"]!["src/a.ts"]!["mutants"]!.AsArray())
            mutant!.AsObject().Remove("status");

        Estimates.Of(baseline, ["src/a.ts"], NoLines, Lines("src/a.test.ts", new LineRange(9, 9))).Should().Equal(new FileEstimate("src/a.ts", 30, 60));
    }

    [Fact]
    public void ABaselineWithoutTestFiles_ReTestsEveryKilledMutant()
    {
        var baseline = Baseline();
        baseline.Remove("testFiles");

        Estimates.Of(baseline, ["src/a.ts"], NoLines, NoLines).Should().Equal(new FileEstimate("src/a.ts", 33, 66));
    }

    [Fact]
    public void AMutantWithoutALocation_SpansTheWholeFile()
    {
        var baseline = new JsonObject
        {
            ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = new JsonArray(new JsonObject { ["id"] = "0" }) } },
        };

        Estimates.Of(baseline, ["src/a.ts"], Lines("src/a.ts", new LineRange(9000, 9000)), NoLines).Should().Equal(new FileEstimate("src/a.ts", 1, 2));
    }

    [Fact]
    public void AMutantWithoutAnEndLine_RunsToTheEnd()
    {
        var mutant = new JsonObject { ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = 3 } } };
        var baseline = new JsonObject { ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = new JsonArray(mutant) } } };

        Estimates.Of(baseline, ["src/a.ts"], Lines("src/a.ts", new LineRange(2, 2)), NoLines).Should().BeEmpty();
        Estimates.Of(baseline, ["src/a.ts"], Lines("src/a.ts", new LineRange(9000, 9000)), NoLines).Should().Equal(new FileEstimate("src/a.ts", 1, 2));
    }

    [Fact]
    public void AnAddedFile_IsEstimatedAtTheBaselinesMutantsPerSourceLine()
    {
        var baseline = Baseline();
        baseline["files"]!["src/a.ts"]!["source"] = string.Concat(Enumerable.Repeat("line\n", 11));
        baseline["files"]!["src/b.ts"]!["source"] = 7;

        Estimates.Added(baseline, new Dictionary<string, int> { ["src/new.ts"] = 10, ["src/one.ts"] = 1, ["src/empty.ts"] = 0 })
            .Should().Equal(new FileEstimate("src/new.ts", 30, 60), new FileEstimate("src/one.ts", 3, 6));
    }

    [Fact]
    public void AnAddedFile_WithNothingMeasured_IsEstimatedAtOneMutantALine()
        => Estimates.Added(Baseline(), new Dictionary<string, int> { ["src/new.ts"] = 10 }).Should().Equal(new FileEstimate("src/new.ts", 10, 20));

    [Fact]
    public void AFileWithoutMutantsOrTestFiles_EstimatesNothing()
    {
        var baseline = new JsonObject { ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject() } };

        Estimates.Of(baseline, ["src/a.ts", "src/gone.ts"], Lines("src/a.ts", LineRange.Whole), Lines("src/a.test.ts", LineRange.Whole)).Should().BeEmpty();
    }
}
