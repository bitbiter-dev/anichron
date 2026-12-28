using Anichron.Tools.Stryker.Runs;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class RunStoreTests : IDisposable
{
    private readonly ScratchDirectory common = new(Path.GetTempPath(), "run-store-");
    private readonly RunStore store;

    public RunStoreTests() => store = new RunStore(common.Path);

    public void Dispose() => common.Dispose();

    private string Folder => Path.Combine(common.Path, "anichron-mutation-runs");

    private static MutationRun Run(int minute, string stack = "backend", int? exitCode = null)
        => new(stack, new DateTimeOffset(2030, 1, 2, 3, minute, 5, TimeSpan.Zero), "feature", "c0ffee", "low", 90.5, exitCode,
            [
                new MutationStep(
                    "App", MutationStep.Mutation, null, ["src/App/Foo.cs"], "f00d", [new Phase("build", 1.5)], 3.5,
                    [new MachineSample(15, "heavy", 2.5, 1)], [new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2, KillerSets: new KillerSets("5ca1e", [["src/App.Tests.Unit/FooTests.cs"]]))], 0),
            ]);

    [Fact]
    public void NoRun_IsAnEmptyDataset() => store.Read().Should().BeEquivalentTo(new RecordedRuns([], 0));

    [Fact]
    public void ARun_IsReadAsItWasSaved()
    {
        store.Save(Run(4));

        store.Read().Should().BeEquivalentTo(new RecordedRuns([Run(4)], 0));
    }

    [Fact]
    public void ARunSavedAgain_ReplacesItsRecord()
    {
        store.Save(Run(4));
        store.Save(Run(4, exitCode: 1));

        store.Read().Runs.Should().ContainSingle().Which.ExitCode.Should().Be(1);
        Directory.EnumerateFiles(Folder).Should().ContainSingle()
            .Which.Should().EndWith($"/20300102T030405-backend-{Environment.ProcessId}.json");
    }

    [Fact]
    public void Runs_AreReadInTheOrderTheyStarted()
    {
        store.Save(Run(6));
        store.Save(Run(4, "ui"));
        store.Save(Run(5));

        store.Read().Runs.Select(run => run.Started.Minute).Should().Equal(4, 5, 6);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData(/*lang=json,strict*/ """{"stack":"backend"}""")]
    public void AFileThatIsNoRecord_IsCountedAndPassedOver(string text)
    {
        store.Save(Run(4));
        File.WriteAllText(Path.Combine(Folder, "0.json"), text);
        File.WriteAllText(Path.Combine(Folder, "half.json.tmp"), "{");

        store.Read().Should().BeEquivalentTo(new RecordedRuns([Run(4)], 1));
    }

    [Fact]
    public void ARecordWithoutAValueItNeeds_IsPassedOver()
    {
        store.Save(Run(4));
        var file = Directory.EnumerateFiles(Folder).Single();
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"c0ffee\"", "null", StringComparison.Ordinal));

        store.Read().Should().BeEquivalentTo(new RecordedRuns([], 1));
    }

    [Fact]
    public void ARetestsRecord_IsReadAsItWasSaved()
    {
        var retest = Run(4) with { MergeBase = "facade", Retest = new RetestOf(DateTimeOffset.UnixEpoch, "ea51e5", ["src/App.Tests.Unit/FooTests.cs"], ["src/App.Tests.Unit/Helper.cs"]) };

        store.Save(retest);

        store.Read().Should().BeEquivalentTo(new RecordedRuns([retest], 0));
    }

    [Fact]
    public void AFailedInitialRun_IsReadAsItWasSaved()
    {
        var run = Run(4);
        var failed = run with { Steps = [run.Steps[0] with { InitialRunFailure = new InitialRunFailure(InitialRunFailure.FailedTests, ["a page shows"], 42) }] };

        store.Save(failed);

        store.Read().Should().BeEquivalentTo(new RecordedRuns([failed], 0));
    }

    [Theory]
    [InlineData("mergeBase")]
    [InlineData("retest")]
    [InlineData("uncommitted")]
    [InlineData("initialRunFailure")]
    public void ARecordFromBeforeAnOptionalField_IsStillRead(string field)
    {
        store.Save(Run(4));
        var file = Directory.EnumerateFiles(Folder).Single();
        var record = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        (record.Remove(field) || record["steps"]![0]!.AsObject().Remove(field)).Should().BeTrue();
        File.WriteAllText(file, record.ToJsonString());

        store.Read().Should().BeEquivalentTo(new RecordedRuns([Run(4)], 0));
    }

    [Fact]
    public void AResultWhoseKillerSetsLeftSomeOut_IsStillRead_WithoutThem()
    {
        store.Save(Run(4));
        var file = Directory.EnumerateFiles(Folder).Single();
        var record = JsonNode.Parse(File.ReadAllText(file))!;
        var result = record["steps"]![0]!["results"]![0]!.AsObject();
        result["killerSets"] = result["distinctKillerSets"]!.DeepClone();
        result.Remove("distinctKillerSets");
        File.WriteAllText(file, record.ToJsonString());

        store.Read().Runs.Should().ContainSingle().Which.Steps[0].Results.Should().Equal(new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2));
    }

    [Fact]
    public void ARecord_HoldsNoValueThatFollowsFromItsOthers()
    {
        store.Save(Run(4));

        var step = JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(Folder).Single()))!["steps"]![0]!.AsObject();
        step.Select(field => field.Key).Should().Equal(
            "project", "kind", "whole", "files", "inputs", "phases", "processorSeconds", "machine", "results", "exitCode", "uncommitted", "initialRunFailure");
        step["results"]![0]!.AsObject().Select(field => field.Key).Should().NotContain("tested");
    }
}
