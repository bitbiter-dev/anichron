using Anichron.Tools.Stryker;
using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class PlanFileTests : IDisposable
{
    private readonly UiCheckout checkout = new();

    public void Dispose() => checkout.Dispose();

    private string Written(PlanFile plan, ShardSplit? estimate)
    {
        var path = checkout.Scratch("deep/plan.json");
        plan.Write(path, estimate);
        return JsonNode.Parse(File.ReadAllText(path))!.ToJsonString();
    }

    [Fact]
    public void APlan_IsWrittenAsTheMatrixAndItsEstimate()
        => Written(new PlanFile(3, ["src/**/*.ts"], [["src/b.ts"], ["src/c.ts", "src/d.ts"]], Full: false), new ShardSplit([["src/b.ts"], ["src/c.ts", "src/d.ts"]], 300, [100, 100, 100]))
            .Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2},{"shard":3}],"mutate":["src/**/*.ts"],"split":[["src/b.ts"],["src/c.ts","src/d.ts"]],"estimate":{"total":300,"shards":[100,100,100]},"carries":[]}""");

    [Fact]
    public void APlanWithoutEstimate_WritesNull()
        => Written(new PlanFile(0, ["src/**/*.ts"], [], Full: false), null)
            .Should().Be(/*lang=json,strict*/ """{"shards":[],"mutate":["src/**/*.ts"],"split":[],"estimate":null,"carries":[]}""");

    [Fact]
    public void AFullPlan_IsMarked()
        => Written(new PlanFile(1, [], [], Full: true), null).Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"mutate":[],"split":[],"estimate":null,"carries":[],"full":true}""");

    [Fact]
    public void ThePlansCarriedFiles_AreWrittenInOrder()
        => Written(new PlanFile(0, [], [], Full: false) { Carries = ["reports/plan.json", "reports/hints.json"] }, null)
            .Should().Be(/*lang=json,strict*/ """{"shards":[],"mutate":[],"split":[],"estimate":null,"carries":["reports/plan.json","reports/hints.json"]}""");

    [Fact]
    public void APlan_IsIndentedJsonEndingInANewline()
    {
        var path = checkout.Scratch("plan.json");
        new PlanFile(1, [], [], Full: false).Write(path, null);

        File.ReadAllText(path).Should().StartWith("{\n  \"shards\"").And.EndWith("}\n");
    }

    [Fact]
    public void APlan_ReadsBackAsWritten()
    {
        var path = checkout.Scratch("plan.json");
        var plan = new PlanFile(3, ["src/**/*.ts", "!src/x.ts"], [["src/a.ts", "src/b.ts"], ["src/c.ts"]], Full: true);
        plan.Write(path, null);

        PlanFile.Read(path).Should().BeEquivalentTo(plan);
    }

    [Fact]
    public void APlansEstimate_ReadsBackAsItsTotal()
    {
        var path = checkout.Scratch("plan.json");
        new PlanFile(2, [], [["src/b.ts"]], Full: false).Write(path, new ShardSplit([["src/b.ts"]], 300, [120, 180]));

        PlanFile.Read(path).Estimate.Should().Be(300);
    }

    [Fact]
    public void APlanWithoutFull_IsNotFull()
    {
        var path = checkout.Scratch("plan.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, /*lang=json,strict*/ """{"shards":[{"shard":1}],"mutate":[],"split":[],"carries":[],"full":false}""");

        PlanFile.Read(path).Full.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, false, false, "planned 1 shard: 150 estimated re-tests")]
    [InlineData(1, false, true, "planned 1 shard: every mutant, estimated re-tests")]
    [InlineData(2, false, false, "planned 2 shards: 150 estimated re-tests; shard 2 takes src/a.ts src/b.ts")]
    [InlineData(3, false, false, "planned 3 shards: 150 estimated re-tests; shard 2 takes src/a.ts src/b.ts; shard 3 takes src/c.ts")]
    [InlineData(1, true, false, "planned 1 shard of a full run: 150 re-tests")]
    [InlineData(2, true, true, "planned 2 shards of a full run: unestimated, re-tests; shard 2 takes src/a.ts src/b.ts")]
    public void TheSummary_SaysTheShardsTheirReTestsAndEachLaterShardsFiles(int shards, bool full, bool unestimated, string summary)
        => new PlanFile(shards, [], [.. new IReadOnlyList<string>[] { ["src/a.ts", "src/b.ts"], ["src/c.ts"] }.Take(shards - 1)], full)
            .Summary(unestimated ? null : new ShardSplit([], 150, [150]))
            .Should().Be(summary);

    [Theory]
    [InlineData(1, "src/a.ts", true)]
    [InlineData(1, "src/b.ts", false)]
    [InlineData(1, "src/c.ts", false)]
    [InlineData(2, "src/b.ts", true)]
    [InlineData(2, "src/c.ts", false)]
    [InlineData(2, "src/a.ts", false)]
    [InlineData(3, "src/c.ts", true)]
    [InlineData(3, "src/b.ts", false)]
    public void AShard_OwnsItsFilesAndShardOneEveryOther(int shard, string file, bool owns)
        => new PlanFile(3, ["src/**/*.ts"], [["src/b.ts"], ["src/c.ts"]], Full: false).Owns(shard, file).Should().Be(owns);

    [Fact]
    public void ASingleShard_OwnsEveryFile() => new PlanFile(1, ["src/**/*.ts"], [], Full: false).Owns(1, "src/a.ts").Should().BeTrue();
}
