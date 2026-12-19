using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class ShardSplitTests
{
    [Fact]
    public void UpToTheCap_IsOneShard()
        => ShardSplit.Of([new("src/shared/a.ts", 600), new("src/shared/b.ts", 400)], 1000)
            .Should().BeEquivalentTo(new ShardSplit([], 1000, [1000]));

    [Fact]
    public void OneOverTheCap_IsTwoShards()
        => ShardSplit.Of([new("src/a.ts", 501), new("src/b.ts", 500)], 1000)
            .Should().BeEquivalentTo(new ShardSplit([["src/b.ts"]], 1001, [501, 500]));

    [Fact]
    public void OverTheCap_TakesAsManyShardsAsTheCapNeeds_LargestFirstOntoTheLightestShard()
    {
        var split = ShardSplit.Of([new("src/d.ts", 300), new("src/b.ts", 800), new("src/c.ts", 500), new("src/a.ts", 900)], 1000);

        split.Should().BeEquivalentTo(new ShardSplit([["src/b.ts"], ["src/c.ts", "src/d.ts"]], 2500, [900, 800, 800]));
    }

    [Fact]
    public void TheShardsBalanceTheirWeights_WhileNoneGoesOverTheCap()
    {
        var split = ShardSplit.Of(
            [new("src/a.ts", 500, 5000), new("src/b.ts", 500, 100), new("src/c.ts", 500, 100), new("src/d.ts", 400, 4000)], 1000);

        split.Should().BeEquivalentTo(new ShardSplit([["src/b.ts", "src/d.ts"]], 1900, [1000, 900]));
    }

    [Fact]
    public void AFileNoShardHasRoomFor_OpensAnotherShard()
        => ShardSplit.Of([new("src/a.ts", 600), new("src/b.ts", 600), new("src/c.ts", 600)], 1000)
            .Should().BeEquivalentTo(new ShardSplit([["src/b.ts"], ["src/c.ts"]], 1800, [600, 600, 600]));

    [Fact]
    public void AFileOverTheCap_TakesAShardOfItsOwn()
        => ShardSplit.Of([new("src/a.ts", 1500), new("src/b.ts", 300)], 1000)
            .Should().BeEquivalentTo(new ShardSplit([["src/b.ts"]], 1800, [1500, 300]));

    [Fact]
    public void ALoneFileOverTheCap_IsOneShard()
        => ShardSplit.Of([new("src/a.ts", 1500)], 1000).Should().BeEquivalentTo(new ShardSplit([], 1500, [1500]));

    [Fact]
    public void ATie_GoesToTheLowerShard()
        => ShardSplit.Of([new("src/b.ts", 4), new("src/a.ts", 4), new("src/c.ts", 4)], 10)
            .Should().BeEquivalentTo(new ShardSplit([["src/b.ts"]], 12, [8, 4]));

    [Fact]
    public void FilesOfOneWeight_GoInPathOrder()
        => ShardSplit.Of([new("src/d.ts", 1), new("src/c.ts", 1), new("src/b.ts", 1), new("src/a.ts", 1)], 2)
            .Split.Should().ContainSingle().Which.Should().Equal("src/b.ts", "src/d.ts");

    [Fact]
    public void AShardsFiles_AreSorted()
        => ShardSplit.Of([new("src/a.ts", 3), new("src/z.ts", 2), new("src/m.ts", 1)], 3)
            .Split.Should().ContainSingle().Which.Should().Equal("src/m.ts", "src/z.ts");

    [Fact]
    public void NoFiles_IsOneShardOfNothing()
        => ShardSplit.Of([], 1000).Should().BeEquivalentTo(new ShardSplit([], 0, [0]));
}
