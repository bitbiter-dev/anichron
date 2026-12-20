using Anichron.Tools.Reports;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class StrykerArgumentsTests
{
    private static PlanFile Plan(int shards, bool full = false)
        => new(shards, UiCheckout.Mutate, [.. new IReadOnlyList<string>[] { ["src/shared/b.ts", "src/app/router.tsx"], ["src/shared/c.ts"] }.Take(shards - 1)], full);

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
    public void AThirdShard_MutatesExactlyItsFiles()
        => StrykerArguments.Shard(Plan(3), 3).Should().Equal("--mutate", "src/shared/c.ts");

    [Fact]
    public void ShardOneOfThree_MutatesTheListWithoutEveryOtherShardsFiles()
        => StrykerArguments.Shard(Plan(3), 1).Should().Equal(
            "--mutate",
            "src/**/*.ts,src/app/router.tsx,!src/**/*.test.ts,!src/**/*.d.ts,!src/i18n/locales/**,!src/shared/b.ts,!src/app/router.tsx,!src/shared/c.ts");

    [Fact]
    public void ShardTwoOfThree_MutatesOnlyItsOwnFiles()
        => StrykerArguments.Shard(Plan(3), 2).Should().Equal("--mutate", "src/shared/b.ts,src/app/router.tsx");

    [Fact]
    public void ASingleShard_IsAPlainRun() => StrykerArguments.Shard(Plan(1), 1).Should().BeEmpty();

    [Fact]
    public void AShardOfAFullPlan_RunsEveryMutantOfItsFiles()
        => StrykerArguments.Shard(Plan(2, full: true), 2).Should().Equal("--force", "--mutate", "src/shared/b.ts,src/app/router.tsx");

    [Fact]
    public void ASingleShardOfAFullPlan_RunsEveryMutant() => StrykerArguments.Shard(Plan(1, full: true), 1).Should().Equal("--force");

    [Fact]
    public void TheRerun_ForcesEachTimeoutSpanOnceOneAtATimeOnALargerBudget()
    {
        var report = new StrykerReport(
            "report.json", UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Timeout", 4), UiReports.Mutant("src/b.ts", "Timeout", 7), UiReports.Mutant("src/b.ts", "Timeout", 7)));

        StrykerArguments.Rerun(WallClockTimeout.In(report, _ => true)).Should().Equal(
            "--force", "--mutate", "src/a.ts:4:2-4:8,src/b.ts:7:2-7:8", "--concurrency", "1", "--timeoutFactor", "4", "--timeoutMS", "60000");
    }
}
