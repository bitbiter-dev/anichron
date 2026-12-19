using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class ShardPlanTests : IDisposable
{
    private readonly UiCheckout checkout = new();
    private readonly FakeScripts scripts = new();

    public ShardPlanTests()
    {
        checkout.Write("src/shared/a.ts", "export const a = 1;\n");
        checkout.Write("src/shared/b.ts", "export const b = 1;\n");
        checkout.Write("src/app/View.tsx", "export const v = 1;\n");
    }

    public void Dispose() => checkout.Dispose();

    private Task<(PlanFile Plan, int Shard)> CheckAsync(string shard, int shards, params string[] split)
        => CheckAsync(shard, new PlanFile(shards, UiCheckout.Mutate, shards > 1 ? [split] : [], Full: false));

    private Task<(PlanFile Plan, int Shard)> CheckAsync(string shard, PlanFile plan)
    {
        var path = checkout.Scratch("plan.json");
        plan.Write(path, null);
        return ShardPlan.CheckAsync(path, shard, checkout.Paths, scripts);
    }

    private static PlanFile ThreeShards(IReadOnlyList<string> two, IReadOnlyList<string> three) => new(3, UiCheckout.Mutate, [two, three], Full: false);

    [Fact]
    public async Task APlanTheConfigMade_IsTheShardsToRun()
    {
        var (plan, shard) = await CheckAsync("2", 2, "src/shared/b.ts");

        plan.Split.Should().ContainSingle().Which.Should().Equal("src/shared/b.ts");
        shard.Should().Be(2);
        scripts.ScopeChecks.Should().ContainSingle().Which.Should().Equal("src/shared/b.ts");
    }

    [Fact]
    public async Task ASingleShard_IsChecked()
        => (await CheckAsync("1", 1)).Shard.Should().Be(1);

    [Fact]
    public async Task NoPlan_IsRefused()
    {
        var path = checkout.Scratch("none.json");

        await FluentActions.Awaiting(() => ShardPlan.CheckAsync(path, "1", checkout.Paths, scripts))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage($"no plan at {path}");
    }

    [Theory]
    [InlineData("3")]
    [InlineData("0")]
    [InlineData("one")]
    [InlineData("-1")]
    public async Task AShardThePlanDoesNotList_IsRefused(string shard)
        => await FluentActions.Awaiting(() => CheckAsync(shard, 2, "src/shared/b.ts"))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage($"shard {shard} is not one of the plan's 2");

    [Fact]
    public async Task APlanUnderAnotherMutateList_IsRefused()
        => await FluentActions.Awaiting(() => CheckAsync("1", new PlanFile(2, ["src/**/*.ts"], [["src/shared/b.ts"]], Full: false)))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("the plan was made under another mutate list than stryker.config.json's");

    [Fact]
    public async Task TwoShardsWithNoFileSplitOff_AreRefused()
        => await FluentActions.Awaiting(() => CheckAsync("1", 2))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("the plan splits no file off for shard 2");

    [Fact]
    public async Task APlanOfThreeShards_ChecksEachShardsFiles()
    {
        var (plan, shard) = await CheckAsync("3", ThreeShards(["src/shared/b.ts"], ["src/shared/a.ts"]));

        plan.Split.Should().HaveCount(2);
        shard.Should().Be(3);
        scripts.ScopeChecks.Should().HaveCount(2);
        scripts.ScopeChecks[0].Should().Equal("src/shared/b.ts");
        scripts.ScopeChecks[1].Should().Equal("src/shared/a.ts");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task FilesSplitOffForAnotherNumberOfShards_AreRefused(int shards)
        => await FluentActions.Awaiting(() => CheckAsync("1", new PlanFile(shards, UiCheckout.Mutate, [["src/shared/b.ts"]], Full: false)))
            .Should().ThrowAsync<UiMutationStopException>()
            .WithMessage($"the plan splits files off for 1 shards after the first of its {shards}");

    [Fact]
    public async Task ALaterShardWithNoFile_IsRefused()
        => await FluentActions.Awaiting(() => CheckAsync("1", ThreeShards(["src/shared/b.ts"], [])))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("the plan splits no file off for shard 3");

    [Fact]
    public async Task AFileInTwoShards_IsRefused()
        => await FluentActions.Awaiting(() => CheckAsync("1", ThreeShards(["src/shared/a.ts", "src/shared/b.ts"], ["src/shared/b.ts"])))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("the plan puts src/shared/b.ts in more than one shard");

    [Fact]
    public async Task ALaterShardsEntryThatIsNotAnExistingFile_NamesItsShard()
        => await FluentActions.Awaiting(() => CheckAsync("2", ThreeShards(["src/shared/b.ts"], ["src/shared/gone.ts"])))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("shard 3's entry src/shared/gone.ts is not the path of an existing file");

    [Fact]
    public async Task ALaterShardsEntryTheMutateListLeavesOut_NamesItsShard()
        => await FluentActions.Awaiting(() => CheckAsync("2", ThreeShards(["src/shared/b.ts"], ["src/app/View.tsx"])))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("shard 3's entries src/app/View.tsx are outside the mutate list");

    [Fact]
    public async Task ACommaInALaterShardsEntry_IsRefused()
        => await FluentActions.Awaiting(() => CheckAsync("2", ThreeShards(["src/shared/b.ts"], ["src/shared/a.ts,src/x.ts"])))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("the mutate entry src/shared/a.ts,src/x.ts holds a comma*");

    [Fact]
    public async Task AMutateEntryWithAComma_IsRefused()
    {
        checkout.Config(["src/**/*.{ts,tsx}"]);

        await FluentActions.Awaiting(() => CheckAsync("1", new PlanFile(2, ["src/**/*.{ts,tsx}"], [["src/shared/b.ts"]], Full: false)))
            .Should().ThrowAsync<UiMutationStopException>()
            .WithMessage("the mutate entry src/**/*.{ts,tsx} holds a comma, which a narrowed list cannot carry");
    }

    [Theory]
    [InlineData("src/shared/a.ts,src/shared/b.ts", "the mutate entry src/shared/a.ts,src/shared/b.ts holds a comma*")]
    [InlineData("src/shared/*.ts", "shard 2's entry src/shared/*.ts is not the path of an existing file")]
    [InlineData("src/shared/b.ts:1-3", "shard 2's entry src/shared/b.ts:1-3 is not the path of an existing file")]
    [InlineData("!src/shared/b.ts", "shard 2's entry !src/shared/b.ts is not the path of an existing file")]
    [InlineData("@(b|c).ts", "shard 2's entry @(b|c).ts is not the path of an existing file")]
    [InlineData("src/shared/gone.ts", "shard 2's entry src/shared/gone.ts is not the path of an existing file")]
    [InlineData("../stryker.config.json", "shard 2's entry ../stryker.config.json is not the path of an existing file")]
    [InlineData("src/../src/shared/a.ts", "shard 2's entry src/../src/shared/a.ts is not the path of an existing file")]
    [InlineData("src/shared", "shard 2's entry src/shared is not the path of an existing file")]
    public async Task ASplitEntryThatIsNotAnExistingFile_IsRefused(string entry, string message)
        => await FluentActions.Awaiting(() => CheckAsync("2", 2, entry))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage(message);

    [Fact]
    public async Task AnAbsolutePath_IsRefusedThoughItExists()
    {
        var file = checkout.Write("src/shared/c.ts", "export const c = 1;\n");

        await FluentActions.Awaiting(() => CheckAsync("2", 2, file))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage($"shard 2's entry {file} is not the path of an existing file");
    }

    [Fact]
    public async Task AFileTheMutateListLeavesOut_IsRefused()
        => await FluentActions.Awaiting(() => CheckAsync("2", 2, "src/shared/b.ts", "src/app/View.tsx"))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("shard 2's entries src/app/View.tsx are outside the mutate list");

    [Fact]
    public async Task SeveralFilesTheMutateListLeavesOut_AreNamed()
    {
        checkout.Write("src/shared/a.test.ts", "export {};\n");

        await FluentActions.Awaiting(() => CheckAsync("2", 2, "src/app/View.tsx", "src/shared/a.test.ts"))
            .Should().ThrowAsync<UiMutationStopException>()
            .WithMessage("shard 2's entries src/app/View.tsx src/shared/a.test.ts are outside the mutate list");
    }
}
