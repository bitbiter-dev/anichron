using Anichron.Testing.Time;
using Anichron.Tools.Mutation;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class PhaseMarkersTests
{
    /// <summary>The phases of a command that prints each of <paramref name="lines"/> a second after the one before, and ends a second after the last.</summary>
    /// <param name="markers">The command's markers.</param>
    /// <param name="lines">Its output.</param>
    private static async Task<IReadOnlyList<Phase>> PhasesAsync(PhaseMarkers markers, params string[] lines)
    {
        await using var timeline = new Timeline();
        await using var log = new PhaseLog(timeline.Clock, markers);
        foreach (var line in lines)
        {
            timeline.Clock.Advance(TimeSpan.FromSeconds(1));
            await log.WriteAsync($"{line}\n".AsMemory(), TestContext.Current.CancellationToken);
        }

        timeline.Clock.Advance(TimeSpan.FromSeconds(1));
        return log.End();
    }

    [Fact]
    public async Task UnitTests_AreBuiltAndThenRun()
        => (await PhasesAsync(SweepPhases.UnitTests, "Determining projects to restore...", "Running tests from App.Tests.Unit.dll (net11.0|arm64)", "Passed!"))
            .Should().Equal(new Phase("build", 2), new Phase("tests", 2));

    [Fact]
    public async Task AStrykerNetSweep_HasFivePhases()
        => (await PhasesAsync(
                SweepPhases.Stryker,
                "[12:00:00 INF] Analysis starting.",
                "[12:00:01 INF] Building solution ../App.slnx.",
                "[12:00:02 INF] Number of tests found: 5 for project App.csproj. Initial test run started.",
                "[12:00:03 INF] 9 mutants created",
                "[12:00:04 INF] Capture mutant coverage using 'CoverageBasedTest' mode.",
                "[12:00:05 INF] 9     total mutants will be tested",
                "mutation progress: 3 of 9 tested"))
            .Should().Equal(new Phase("analysis", 2), new Phase("build", 1), new Phase("initial test run", 2), new Phase("coverage", 1), new Phase("mutants", 2));

    [Fact]
    public async Task AStrykerJSRun_HasThreePhases()
        => (await PhasesAsync(
                StrykerLog.Phases,
                "12:00:00 (7) INFO ProjectReader Found 1 of 9 file(s) to be mutated.",
                "12:00:01 (7) INFO DryRunExecutor Starting initial test run (vitest test runner with \"perTest\" coverage analysis). This may take a while.",
                "12:00:02 (7) INFO DryRunExecutor Initial test run succeeded. Ran 5 tests in 1 second.",
                "Mutation testing 50% (elapsed: <1m, remaining: <1m) 3/6 tested"))
            .Should().Equal(new Phase("start", 2), new Phase("initial test run", 1), new Phase("mutants", 2));
}
