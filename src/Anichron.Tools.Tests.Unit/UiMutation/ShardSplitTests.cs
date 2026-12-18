using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class ShardSplitTests
{
    [Fact]
    public void UnderTheBar_IsOneShard()
    {
        var split = ShardSplit.Of([new("src/shared/a.ts", 150), new("src/shared/b.ts", 40)], 200);

        split.Should().BeEquivalentTo(new ShardSplit([], 190, [190]));
    }

    [Fact]
    public void OverTheBar_SplitsWholeFilesLargestFirstOntoTheLighterShard()
    {
        var split = ShardSplit.Of([new("src/shared/a.ts", 150), new("src/shared/b.ts", 120), new("src/app/router.tsx", 30)], 200);

        split.Split.Should().Equal("src/app/router.tsx", "src/shared/b.ts");
        split.Total.Should().Be(300);
        split.Shards.Should().Equal(150, 150);
    }

    [Fact]
    public void ATie_GoesToShardOne()
    {
        var split = ShardSplit.Of([new("src/b.ts", 100), new("src/a.ts", 100), new("src/c.ts", 100)], 0);

        split.Split.Should().Equal("src/b.ts");
        split.Shards.Should().Equal(200, 100);
    }

    [Fact]
    public void FilesOfOneEstimate_GoInPathOrder()
    {
        var split = ShardSplit.Of([new("src/d.ts", 10), new("src/c.ts", 10), new("src/b.ts", 10), new("src/a.ts", 10)], 0);

        split.Split.Should().Equal("src/b.ts", "src/d.ts");
    }

    [Fact]
    public void ExactlyTheBar_IsOneShard()
        => ShardSplit.Of([new("src/a.ts", 100), new("src/b.ts", 100)], 200).Shards.Should().Equal(200);

    [Fact]
    public void OneFileOverTheBar_StaysOneShard()
        => ShardSplit.Of([new("src/a.ts", 500)], 200).Should().BeEquivalentTo(new ShardSplit([], 500, [500]));

    [Fact]
    public void ABarBelowZero_SplitsEvenNothingWorth()
        => ShardSplit.Of([new("src/a.ts", 1), new("src/b.ts", 1)], -1).Shards.Should().Equal(1, 1);

    [Fact]
    public void NoFiles_IsOneShardOfNothing()
        => ShardSplit.Of([], -1).Should().BeEquivalentTo(new ShardSplit([], 0, [0]));
}
