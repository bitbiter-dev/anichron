using Anichron.Tools.MutationRuns;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.MutationRuns;

public sealed class RunsReportTests
{
    private static MutationStep Step(string project, string kind, params Phase[] phases) => new(project, kind, null, [], null, phases, 0, [], [], 0);

    private static MutationStep Mutation(string project, double before, double mutants, params FileResult[] results)
        => Step(project, MutationStep.Mutation, new Phase("build", before), new Phase("mutants", mutants)) with { Results = results };

    private static FileResult Killed(string file, int mutants, int tests = 0) => new(file, mutants, 0, 0, 0, 0, tests);

    private static MutationRun Run(int day, params MutationStep[] steps)
        => new(MutationRun.Backend, new DateTimeOffset(2030, 1, day, 0, 0, 0, TimeSpan.Zero), null, "c0ffee", null, steps.Sum(step => step.Seconds), 0, steps);

    private static MachineSample[] Samples(params (double At, string? Thermal, double? Load, int? Others)[] samples)
        => [.. samples.Select(sample => new MachineSample(sample.At, sample.Thermal, sample.Load, sample.Others))];

    /// <summary>The rows of the table whose title starts with <paramref name="title"/>, its header first, each cell apart.</summary>
    /// <param name="title">The start of the title.</param>
    /// <param name="runs">The runs reported on.</param>
    private static List<string> Table(string title, params MutationRun[] runs)
        => [.. RunsReport.Of(new RecordedRuns(runs, 0))
            .SkipWhile(line => !line.StartsWith(title, StringComparison.Ordinal))
            .Skip(1)
            .TakeWhile(line => line.Length > 0)
            .Select(line => string.Join('|', line.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))];

    [Fact]
    public void WithoutARun_ItSaysSo()
    {
        RunsReport.Of(new RecordedRuns([], 0)).Should().Equal("no run is recorded", "");
        RunsReport.Of(new RecordedRuns([], 2)).Should().Equal("no run is recorded; files that hold no readable record: 2", "");
    }

    [Fact]
    public void TheOverview_CountsTheRunsTheirTimeAndTheStoppedOnes()
        => RunsReport.Of(new RecordedRuns([Run(2, Mutation("App", 10, 50)), Run(3) with { ExitCode = null }, Run(9, Mutation("App", 0, 30))], 1)).First()
            .Should().Be("runs: 3, 2030-01-02 to 2030-01-09, 1m 30s; stopped: 1; files that hold no readable record: 1");

    [Fact]
    public void TheTimeByProject_IsPerStep_TheCostliestFirst_WithItsPhasesAndCores()
        => Table(
                "Time by project",
                Run(2, Step("App", MutationStep.UnitTests, new Phase("build", 20), new Phase("tests", 10)), Mutation("App", 10, 50, Killed("a.cs", 3)) with { ProcessorSeconds = 100 }),
                Run(3, Mutation("App", 30, 60, Killed("a.cs", 4)) with
                {
                    ProcessorSeconds = 275,
                    Phases = [new Phase("lock wait", 35), new Phase("build", 30), new Phase("mutants", 60)],
                }))
            .Should().Equal(
                "project|step|times|time|mutants tested|cores used|phases",
                "App|mutation|2|3m 05s|7|2.5|mutants 59%, build 22%, lock wait 19%",
                "App|unit tests|1|0m 30s|0|0.0|build 67%, tests 33%");

    [Fact]
    public void AStepThatOnlyWaited_UsedNoCores()
        => Table("Time by project", Run(2, Step("App", MutationStep.Mutation, new Phase("lock wait", 40))))[1]
            .Should().Be("App|mutation|1|0m 40s|0|-|lock wait 100%");

    [Fact]
    public void AStepThatFoundOnlyUncoveredMutants_MeasuredSomethingNew()
        => Table(
                "Steps that measured nothing new",
                Run(2, Mutation("UI", 5, 0, new FileResult("a.ts", 0, 0, 1, 0, 0, 0)), Mutation("UI", 5, 0)))
            .Should().Equal("reason|project|step|times|time", "it tested no mutant|UI|mutation|1|0m 05s");

    [Fact]
    public void StepsThatMeasuredNothingNew_AreCountedOnceEachByReason()
    {
        var first = Mutation("App", 10, 50, Killed("a.cs", 3)) with { Inputs = "f00d" };
        var tests = Step("App", MutationStep.UnitTests, new Phase("tests", 7)) with { Inputs = "f00d" };

        Table(
                "Steps that measured nothing new",
                Run(2, first with { ExitCode = null }, first, tests),
                Run(3, first with { Phases = [new Phase("lock wait", 100), new Phase("mutants", 40)] }, tests, first with { Inputs = "beef" }),
                Run(4, first with { Project = "Other" }, first with { Results = [], ExitCode = 1 }, Mutation("Other", 5, 0), Mutation("App", 1, 1, Killed("a.cs", 1)), Mutation("App", 1, 1, Killed("a.cs", 1))))
            .Should().Equal(
                "reason|project|step|times|time",
                "nothing it is built from had changed since it last passed|App|mutation|2|1m 40s",
                "stopped before it ended|App|mutation|1|1m 00s",
                "nothing it is built from had changed since it last passed|App|unit tests|1|0m 07s",
                "it tested no mutant|Other|mutation|1|0m 05s");
    }

    [Fact]
    public void FailedInitialRuns_AreNamedWithTheirKindLoadSeedAndTests()
    {
        var failed = Mutation("UI", 10, 0);

        Table(
                "Initial test runs that failed",
                Run(2, failed with
                {
                    Machine = Samples((5, "nominal", 100, 0), (10, "nominal", 60, 0)),
                    InitialRunFailure = new InitialRunFailure(InitialRunFailure.FailedTests, ["a page shows", "a burst opens"], 42),
                }),
                Run(3, failed, failed with { Kind = MutationStep.Rerun, InitialRunFailure = new InitialRunFailure(InitialRunFailure.TimeLimit, [], 7) }))
            .Should().Equal(
                "day|project|step|kind|load|shuffle seed|failed tests",
                "2030-01-02|UI|mutation|failed tests|80.0|42|a page shows; a burst opens",
                "2030-01-03|UI|re-run|time limit|-|7|-");
    }

    [Fact]
    public void ARerunAfterAFailedStep_WasNeeded()
    {
        var tests = Step("App", MutationStep.UnitTests, new Phase("tests", 7)) with { Inputs = "f00d" };

        Table("Steps that measured nothing new", Run(2, tests with { ExitCode = 1 }, tests with { ExitCode = 1 }, tests)).Should().BeEmpty();
    }

    [Fact]
    public void AStoppedStep_IsLeftOutOfTheCoresUsed()
    {
        var step = Mutation("App", 10, 50) with { ProcessorSeconds = 180 };

        Table("Time by project", Run(2, step, step with { ProcessorSeconds = 1, ExitCode = null }), Run(3, step with { Project = "Other", ExitCode = null }))
            .Should().Contain(row => row.StartsWith("App|mutation|2|2m 00s|0|3.0|", StringComparison.Ordinal))
            .And.Contain(row => row.StartsWith("Other|mutation|1|1m 00s|0|-|", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectsMutatedWhole_AreGroupedByTheirReason()
        => Table(
                "Projects mutated whole",
                Run(2, Mutation("App", 10, 50) with { Whole = "asked for" }, Mutation("App", 1, 1) with { Whole = "a helper changed" }, Mutation("App", 1, 1)),
                Run(3, Step("App", MutationStep.Mutation, new Phase("lock wait", 9), new Phase("mutants", 6)) with { Whole = "asked for" }))
            .Should().Equal("project|times|time|reason", "App|2|1m 06s|asked for", "App|1|0m 02s|a helper changed");

    [Fact]
    public void TheCostliestFiles_ShareEachStepsMutantTimeByTheirMutantsAndTests()
        => Table(
                "The 15 files",
                Run(2, Mutation("App", 10, 100, Killed("a.cs", 5, 25), Killed("b.cs", 10, 60), new FileResult("none.cs", 0, 0, 4, 0, 0, 0))),
                Run(3, Mutation("App", 10, 60, Killed("a.cs", 5, 5)), Mutation("Other", 9, 0)))
            .Should().Equal("file|times|time|mutants tested|tests per mutant", "a.cs|2|1m 30s|10|3.0", "b.cs|1|1m 10s|10|6.0");

    [Fact]
    public void TheCostliestFiles_ShareAStepsMutantTimeByTheTimesItsReportMeasured()
        => Table(
                "The 15 files",
                Run(2, Mutation(
                    "UI",
                    10,
                    100,
                    Killed("many.ts", 9, 90) with { Seconds = 20 },
                    Killed("slow.ts", 1, 1) with { Seconds = 60 },
                    new FileResult("errored.ts", 0, 0, 0, 0, 1, 5))),
                Run(3, Mutation("UI", 10, 40, Killed("none.ts", 1, 1) with { Seconds = 0 })))
            .Should().Equal(
                "file|times|time|mutants tested|tests per mutant",
                "slow.ts|1|1m 15s|1|1.0",
                "none.ts|1|0m 40s|1|1.0",
                "many.ts|1|0m 25s|9|10.0",
                "errored.ts|1|0m 00s|1|5.0");

    [Fact]
    public void OnlyFifteenFiles_AreNamed()
        => Table("The 15 files", Run(2, Mutation("App", 0, 100, [.. Enumerable.Range(1, 16).Select(number => Killed($"{number}.cs", number))])))
            .Should().HaveCount(16).And.NotContain(row => row.StartsWith("1.cs", StringComparison.Ordinal));

    [Fact]
    public void TheMachine_IsComparedPerProject_ByItsStateThroughMostOfTheStep()
    {
        var step = Mutation("App", 30, 60, Killed("a.cs", 40)) with { ProcessorSeconds = 270, Whole = "asked for" };

        Table(
                "Whole projects mutated",
                Run(2, step with { Machine = Samples((15, "nominal", 2, 0), (30, "nominal", 4, 0), (45, "heavy", 6, 1)) }),
                Run(3, step with
                {
                    Phases = [new Phase("lock wait", 30), new Phase("build", 50), new Phase("mutants", 100)],
                    Machine = Samples((15, "nominal", 90, 3), (30, "nominal", 90, 3), (45, "moderate", 5.04, 1), (60, "heavy", null, 2), (75, "nominal", 5.04, 0)),
                }),
                Run(4, step with { Machine = Samples((15, "nominal", 1, 0), (30, "heavy", 1, 1)) }) with { Power = "low" },
                Run(5, step, step with { Results = [] }, step with { Kind = MutationStep.Rerun }, step with { Whole = null }),
                Run(6, step with { Project = "Aardvark", Phases = [new Phase("build", 10), new Phase("mutants", 20)] }),
                Run(7, step with { Machine = Samples((15, "nominal", 2, 1)) }))
            .Should().Equal(
                "project|thermal pressure|other heavy commands|power|times|before the mutants, each|seconds per mutant|cores used|load",
                "Aardvark|-|-|-|1|0m 10s|0.50|9.0|-",
                "App|-|-|-|1|0m 30s|1.50|3.0|-",
                "App|nominal|no|-|1|0m 30s|1.50|3.0|4.0",
                "App|nominal|no|low|1|0m 30s|1.50|3.0|1.0",
                "App|nominal|yes|-|1|0m 30s|1.50|3.0|2.0",
                "App|raised|yes|-|1|0m 50s|2.50|1.8|5.0");
    }

    [Fact]
    public void TheMachinesRows_AverageTheStepsInTheSameState()
    {
        var ran = Mutation("App", 10, 60, Killed("a.cs", 10)) with { Whole = "asked for" };
        var other = Mutation("App", 30, 21, Killed("a.cs", 30)) with { Whole = "a helper changed" };

        Table("Whole projects mutated", Run(2, ran, other))[1].Should().Be("App|-|-|-|2|0m 20s|2.03|0.0|-");
    }
}
