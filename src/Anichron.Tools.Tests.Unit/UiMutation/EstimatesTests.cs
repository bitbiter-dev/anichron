using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class EstimatesTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<LineRange>> NoLines = new Dictionary<string, IReadOnlyList<LineRange>>();

    /// <summary>
    /// A baseline whose src/a.ts has 10 mutants on line 2 covered by test 0, 20 on line 4, and 3 spanning lines 1 to 5;
    /// src/b.ts 4 static mutants and 6 killed by test 2. Tests 0 and 1 are in a.test.ts, 2 in other.test.ts.
    /// </summary>
    private static JsonObject Baseline()
    {
        var a = new JsonArray();
        Add(a, 10, line: 2, coveredBy: "0");
        Add(a, 20, line: 4);
        Add(a, 3, line: 1, end: 5);
        var b = new JsonArray();
        Add(b, 4, line: 1, isStatic: true);
        Add(b, 6, line: 3, killedBy: "2");
        return new JsonObject
        {
            ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = a }, ["src/b.ts"] = new JsonObject { ["mutants"] = b } },
            ["testFiles"] = new JsonObject
            {
                ["src/a.test.ts"] = new JsonObject { ["tests"] = new JsonArray(Test("0"), Test("1")) },
                ["src/other.test.ts"] = new JsonObject { ["tests"] = new JsonArray(Test("2")) },
            },
        };
    }

    private static JsonObject Test(string id) => new() { ["id"] = id, ["name"] = $"test {id}" };

    private static void Add(JsonArray mutants, int count, int line, int? end = null, string? coveredBy = null, string? killedBy = null, bool isStatic = false)
    {
        for (var i = 0; i < count; i++)
        {
            var mutant = new JsonObject
            {
                ["id"] = $"{mutants.Count}",
                ["static"] = isStatic,
                ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = line }, ["end"] = new JsonObject { ["line"] = end ?? line } },
            };
            if (coveredBy is not null)
                mutant["coveredBy"] = new JsonArray(coveredBy);
            if (killedBy is not null)
                mutant["killedBy"] = new JsonArray(killedBy);
            mutants.Add(mutant);
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<LineRange>> Lines(string path, params LineRange[] ranges)
        => new Dictionary<string, IReadOnlyList<LineRange>> { [path] = ranges };

    [Fact]
    public void AChangedLine_ReTestsTheMutantsOnIt()
        => Estimates.Of(Baseline(), [], ["src/a.ts"], Lines("src/a.ts", new LineRange(4, 4)))
            .Should().Equal(new FileEstimate("src/a.ts", 23));

    [Fact]
    public void ARangeTouchingAMutantsEnds_ReTestsIt()
        => Estimates.Of(Baseline(), [], ["src/a.ts"], Lines("src/a.ts", new LineRange(5, 7))).Should().Equal(new FileEstimate("src/a.ts", 3));

    [Fact]
    public void ARangeBeforeAMutant_ReTestsNoneOfIt()
        => Estimates.Of(Baseline(), [], ["src/a.ts"], Lines("src/a.ts", new LineRange(6, 6))).Should().BeEmpty();

    [Fact]
    public void AChangedTestFile_ReTestsWhatItsTestsCoverAndTheStaticOnes()
        => Estimates.Of(Baseline(), ["src/a.test.ts"], ["src/a.ts", "src/b.ts"], NoLines)
            .Should().Equal(new FileEstimate("src/a.ts", 10), new FileEstimate("src/b.ts", 4));

    [Fact]
    public void AChangedTestFile_ReTestsWhatItsTestsKilled()
        => Estimates.Of(Baseline(), ["src/other.test.ts"], ["src/b.ts"], NoLines).Should().Equal(new FileEstimate("src/b.ts", 10));

    [Fact]
    public void NoChangedTest_ReTestsNoStaticMutant()
        => Estimates.Of(Baseline(), ["src/a.ts"], ["src/b.ts"], NoLines).Should().BeEmpty();

    [Fact]
    public void ATestAndALine_AddUpWithoutCountingAMutantTwice()
        => Estimates.Of(Baseline(), ["src/a.test.ts"], ["src/a.ts"], Lines("src/a.ts", new LineRange(2, 4)))
            .Should().Equal(new FileEstimate("src/a.ts", 33));

    [Fact]
    public void AMutantWithoutALocation_SpansTheWholeFile()
    {
        var baseline = new JsonObject
        {
            ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = new JsonArray(new JsonObject { ["id"] = "0" }) } },
        };

        Estimates.Of(baseline, [], ["src/a.ts"], Lines("src/a.ts", new LineRange(9000, 9000))).Should().Equal(new FileEstimate("src/a.ts", 1));
    }

    [Fact]
    public void AMutantWithoutAnEndLine_RunsToTheEnd()
    {
        var mutant = new JsonObject { ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = 3 } } };
        var baseline = new JsonObject { ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["mutants"] = new JsonArray(mutant) } } };

        Estimates.Of(baseline, [], ["src/a.ts"], Lines("src/a.ts", new LineRange(2, 2))).Should().BeEmpty();
        Estimates.Of(baseline, [], ["src/a.ts"], Lines("src/a.ts", new LineRange(9000, 9000))).Should().Equal(new FileEstimate("src/a.ts", 1));
    }

    [Fact]
    public void AFileWithoutMutantsOrTestFiles_EstimatesNothing()
    {
        var baseline = new JsonObject { ["files"] = new JsonObject { ["src/a.ts"] = new JsonObject() } };

        Estimates.Of(baseline, ["src/a.test.ts"], ["src/a.ts", "src/gone.ts"], Lines("src/a.ts", LineRange.Whole)).Should().BeEmpty();
    }
}
