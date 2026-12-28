using Anichron.Tools.Stryker;
using Anichron.Tools.Stryker.Runs;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class KillerSetsTests
{
    private static readonly Dictionary<string, string> testFiles = new()
    {
        ["1"] = "FooTests.cs",
        ["2"] = "FooTests.cs",
        ["3"] = "BarTests.cs",
        ["4"] = "ZooTests.cs",
    };

    private static JsonArray Ids(string[] ids) => [.. ids.Select(id => JsonValue.Create(id))];

    private static JsonObject Mutant(string status, string[] killedBy, params string[] coveredBy)
        => new() { ["id"] = "1", ["status"] = status, ["killedBy"] = Ids(killedBy), ["coveredBy"] = Ids(coveredBy) };

    private static KillerSets Of(params JsonObject[] mutants)
        => KillerSets.Of(new JsonObject { ["source"] = "abc", ["mutants"] = new JsonArray([.. mutants]) }, testFiles);

    private static void Holds(KillerSets killers, params string[][] sets)
        => killers.Sets.Should().BeEquivalentTo(sets, options => options.WithStrictOrdering());

    [Fact]
    public void TheSource_IsTheSha256OfItsText()
        => Of().Source.Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");

    [Fact]
    public void AKilledMutant_IsASetOfTheFilesOfItsKillers_EachOnceAndSorted()
        => Holds(Of(Mutant("Killed", ["1", "3", "2"], "1", "2", "3", "4")), ["BarTests.cs", "FooTests.cs"]);

    [Fact]
    public void EachDistinctSet_IsKept_ThoughItContainsAnother()
        => Holds(
            Of(Mutant("Killed", ["1", "3"]), Mutant("Killed", ["2"]), Mutant("Killed", ["1"]), Mutant("Killed", ["3", "4"]), Mutant("Killed", ["1", "4", "3"])),
            ["BarTests.cs", "FooTests.cs"],
            ["FooTests.cs"],
            ["BarTests.cs", "ZooTests.cs"],
            ["BarTests.cs", "FooTests.cs", "ZooTests.cs"]);

    [Fact]
    public void ATimedOutMutant_HasEachFileThatCoversItAsASet()
        => Holds(Of(Mutant("Timeout", [], "4", "1", "2")), ["FooTests.cs"], ["ZooTests.cs"]);

    [Fact]
    public void ADetectedMutantThatNamesNoTest_IsAnEmptySet()
    {
        var bare = new JsonObject { ["id"] = "1", ["status"] = "Timeout" };

        Holds(Of(Mutant("Killed", ["1"]), bare), ["FooTests.cs"], []);
    }

    [Theory]
    [InlineData("Survived")]
    [InlineData("NoCoverage")]
    [InlineData("Ignored")]
    [InlineData("RuntimeError")]
    public void AMutantNoTestDetected_HasNoSet(string status) => Of(Mutant(status, [], "1")).Sets.Should().BeEmpty();

    [Fact]
    public void EachTest_IsFoundInItsFile()
    {
        static JsonObject File(params string[] ids) => new() { ["tests"] = new JsonArray([.. ids.Select(id => new JsonObject { ["id"] = id })]) };
        var report = new StrykerReport("report.json", new JsonObject { ["testFiles"] = new JsonObject { ["Foo.cs"] = File("a", "b"), ["Bar.cs"] = File("c") } });

        KillerSets.TestFiles(report, file => $"src/{file}").Should().Equal(
            new Dictionary<string, string> { ["a"] = "src/Foo.cs", ["b"] = "src/Foo.cs", ["c"] = "src/Bar.cs" });
    }
}
