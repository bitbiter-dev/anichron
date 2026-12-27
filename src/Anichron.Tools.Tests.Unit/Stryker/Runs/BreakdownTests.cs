using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class BreakdownTests
{
    private static MutationStep Step(string kind, IReadOnlyList<Phase> phases, IReadOnlyList<string?> thermal, params FileResult[] results)
        => new("App", kind, null, [], null, phases, 0, [.. thermal.Select(level => new MachineSample(0, level, null, null))], results, 0);

    private static IEnumerable<string> Of(double seconds, params MutationStep[] steps)
        => Breakdown.Of(new MutationRun(MutationRun.Backend, DateTimeOffset.UnixEpoch, null, "c0ffee", null, seconds, 0, steps));

    [Fact]
    public void ARun_SaysItsTimeAndEachStepsByPhase()
        => Of(
                200,
                Step(MutationStep.UnitTests, [new Phase("build", 20), new Phase("tests", 9.6)], []),
                Step(MutationStep.Mutation, [new Phase("lock wait", 60), new Phase("mutants", 65)], ["moderate", "heavy", null, "nominal"],
                    new FileResult("src/App/Foo.cs", 5, 1, 9, 0, 0, 0), new FileResult("src/App/Bar.cs", 6, 0, 0, 0, 0, 0)))
            .Should().Equal(
                "== this run: 3m 20s",
                "App unit tests: 0m 30s (build 0m 20s, tests 0m 10s)",
                "App mutation: 2m 05s (lock wait 1m 00s, mutants 1m 05s), mutants tested: 12, thermal pressure up to heavy",
                "every recorded run: scripts/mutation-runs.sh");

    [Theory]
    [InlineData(0, "0m 00s")]
    [InlineData(59.4, "0m 59s")]
    [InlineData(59.6, "1m 00s")]
    [InlineData(3725, "62m 05s")]
    public void ATime_IsInMinutesAndSeconds(double seconds, string text) => Breakdown.Time(seconds).Should().Be(text);
}
