using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class StrykerArgumentsTests
{
    private static PlanFile Plan(int shards, bool full = false)
        => new(shards, UiCheckout.Mutate, shards == 2 ? ["src/shared/b.ts", "src/app/router.tsx"] : [], full);

    [Fact]
    public void AChangedRun_PassesNothing() => StrykerArguments.Changed(all: false).Should().BeEmpty();

    [Fact]
    public void AChangedRunOfEveryMutant_Forces() => StrykerArguments.Changed(all: true).Should().Equal("--force");

    [Fact]
    public void ShardTwo_MutatesExactlyItsFiles()
        => StrykerArguments.Shard(Plan(2), 2).Should().Equal("--mutate", "src/shared/b.ts,src/app/router.tsx");

    [Fact]
    public void ShardOne_MutatesTheListWithoutShardTwosFiles()
        => StrykerArguments.Shard(Plan(2), 1).Should().Equal(
            "--mutate",
            "src/**/*.ts,src/app/router.tsx,!src/**/*.test.ts,!src/**/*.d.ts,!src/i18n/locales/**,!src/shared/b.ts,!src/app/router.tsx");

    [Fact]
    public void ASingleShard_IsAPlainRun() => StrykerArguments.Shard(Plan(1), 1).Should().BeEmpty();

    [Fact]
    public void AShardOfAFullPlan_RunsEveryMutantOfItsFiles()
        => StrykerArguments.Shard(Plan(2, full: true), 2).Should().Equal("--force", "--mutate", "src/shared/b.ts,src/app/router.tsx");

    [Fact]
    public void ASingleShardOfAFullPlan_RunsEveryMutant() => StrykerArguments.Shard(Plan(1, full: true), 1).Should().Equal("--force");
}
