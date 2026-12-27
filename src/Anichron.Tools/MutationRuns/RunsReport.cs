using Anichron.Tools.Stryker.Runs;
using System.Globalization;

namespace Anichron.Tools.MutationRuns;

/// <summary>Where the time of the recorded runs went, and what a change could save of it.</summary>
internal static class RunsReport
{
    private const int filesShown = 15;
    private const string unknown = "-";

    /// <summary>The report's lines.</summary>
    /// <param name="recorded">The runs.</param>
    public static IEnumerable<string> Of(RecordedRuns recorded)
    {
        var steps = recorded.Runs.SelectMany(run => run.Steps.Select(step => new RanStep(run, step))).ToList();
        return
        [
            Overview(recorded),
            "",
            .. Projects(steps),
            .. NothingNew(steps),
            .. FailedInitialRuns(steps),
            .. Whole(steps),
            .. Files(steps),
            .. MachineStates(steps),
        ];
    }

    private static string Overview(RecordedRuns recorded)
    {
        var unreadable = recorded.Unreadable > 0 ? $"; files that hold no readable record: {recorded.Unreadable}" : "";
        return recorded.Runs is [var first, ..] runs
            ? $"runs: {runs.Count}, {Day(first)} to {Day(runs[^1])}, {Breakdown.Time(runs.Sum(run => run.Seconds))}; stopped: {runs.Count(run => run.ExitCode is null)}{unreadable}"
            : $"no run is recorded{unreadable}";
    }

    private static IEnumerable<string> Projects(IReadOnlyList<RanStep> steps)
        => TextTable.Of(
            "Time by project",
            ["project", "step", "times", "time", "mutants tested", "cores used", "phases"],
            Costliest(steps.GroupBy(ran => (ran.Step.Project, ran.Step.Kind)), ran => ran.Step.Seconds)
                .Select(IReadOnlyList<string> (group) =>
                [
                    group.Key.Project, group.Key.Kind, Count(group), Time(group, step => step.Seconds), $"{group.Sum(ran => ran.Step.Tested)}", Cores(group), Phases(group),
                ]));

    private static IEnumerable<string> NothingNew(IReadOnlyList<RanStep> steps)
    {
        var passed = new HashSet<(string Project, string Kind, string Inputs)>();
        var reasons = new List<(string Reason, RanStep Ran)>();
        foreach (var ran in steps)
        {
            var step = ran.Step;
            if (step.ExitCode is null)
                reasons.Add(("stopped before it ended", ran));
            else if (step.Inputs is { } inputs && passed.Contains((step.Project, step.Kind, inputs)))
                reasons.Add(("nothing it is built from had changed since it last passed", ran));
            else if (step.Kind != MutationStep.UnitTests && step.Results.Count == 0)
                reasons.Add(("it tested no mutant", ran));

            if (step is { ExitCode: 0, Inputs: { } passedOn })
                passed.Add((step.Project, step.Kind, passedOn));
        }

        return TextTable.Of(
            "Steps that measured nothing new, without the wait for the lock",
            ["reason", "project", "step", "times", "time"],
            Costliest(reasons.GroupBy(step => (step.Reason, step.Ran.Step.Project, step.Ran.Step.Kind), step => step.Ran), ran => ran.Step.WorkSeconds)
                .Select(IReadOnlyList<string> (group) =>
                    [group.Key.Reason, group.Key.Project, group.Key.Kind, Count(group), Time(group, step => step.WorkSeconds)]));
    }

    private static IEnumerable<string> FailedInitialRuns(IReadOnlyList<RanStep> steps)
        => TextTable.Of(
            "Initial test runs that failed, so no mutant was tested",
            ["day", "project", "step", "kind", "load", "shuffle seed", "failed tests"],
            steps.Where(ran => ran.Step.InitialRunFailure is not null)
                .Select(IReadOnlyList<string> (ran) =>
                [
                    Day(ran.Run),
                    ran.Step.Project,
                    ran.Step.Kind,
                    ran.Step.InitialRunFailure!.Kind,
                    Load([ran]),
                    $"{ran.Step.InitialRunFailure.Seed}",
                    ran.Step.InitialRunFailure.Tests is [_, ..] tests ? string.Join("; ", tests) : unknown,
                ]));

    private static IEnumerable<string> Whole(IReadOnlyList<RanStep> steps)
        => TextTable.Of(
            "Projects mutated whole, without the wait for the lock",
            ["project", "times", "time", "reason"],
            Costliest(steps.Where(ran => ran.Step.Whole is not null).GroupBy(ran => (ran.Step.Project, ran.Step.Whole)), ran => ran.Step.WorkSeconds)
                .Select(IReadOnlyList<string> (group) => [group.Key.Project, Count(group), Time(group, step => step.WorkSeconds), group.Key.Whole!]));

    private static IEnumerable<string> Files(IReadOnlyList<RanStep> steps)
        => TextTable.Of(
            $"The {filesShown} files whose mutants took longest: each step's time shared out by the times its report measured, or else by mutants and the tests that cover them",
            ["file", "times", "time", "mutants tested", "tests per mutant"],
            Costliest(steps.SelectMany(ran => FileCost.In(ran.Step)).GroupBy(cost => cost.Result.File), cost => cost.Seconds)
                .Take(filesShown)
                .Select(IReadOnlyList<string> (group) =>
                [
                    group.Key,
                    $"{group.Count()}",
                    Breakdown.Time(group.Sum(cost => cost.Seconds)),
                    $"{group.Sum(cost => cost.Result.Tested)}",
                    Tenths(group.Sum(cost => cost.Result.Tests), group.Sum(cost => cost.Result.Tested)),
                ]));

    private static IEnumerable<string> MachineStates(IReadOnlyList<RanStep> steps)
        => TextTable.Of(
            "Whole projects mutated, by the state of the machine through most of the step",
            ["project", "thermal pressure", "other heavy commands", "power", "times", "before the mutants, each", "seconds per mutant", "cores used", "load"],
            steps.Where(ran => ran.Step is { Kind: MutationStep.Mutation, Whole: not null, Tested: > 0 })
                .GroupBy(ran => (
                    ran.Step.Project,
                    Thermal: Mostly(ran, sample => sample.Thermal is { } level ? level != Machine.ThermalLevels[0] : null),
                    Others: Mostly(ran, sample => sample.Others > 0),
                    Power: ran.Run.Power ?? unknown))
                .OrderBy(group => group.Key.Project, StringComparer.Ordinal)
                .ThenBy(group => group.Key.Thermal)
                .ThenBy(group => group.Key.Others)
                .ThenBy(group => group.Key.Power, StringComparer.Ordinal)
                .Select(IReadOnlyList<string> (group) =>
                [
                    group.Key.Project,
                    Said(group.Key.Thermal, "raised", "nominal"),
                    Said(group.Key.Others, "yes", "no"),
                    group.Key.Power,
                    Count(group),
                    Breakdown.Time(group.Average(ran => ran.Step.WorkSeconds - ran.Step.SecondsIn(PhaseNames.Mutants))),
                    Ratio(group.Sum(ran => ran.Step.SecondsIn(PhaseNames.Mutants)), group.Sum(ran => ran.Step.Tested), "0.00"),
                    Cores(group),
                    Load(group),
                ]));

    private static IOrderedEnumerable<IGrouping<TKey, T>> Costliest<TKey, T>(IEnumerable<IGrouping<TKey, T>> groups, Func<T, double> seconds)
        => groups.OrderByDescending(group => group.Sum(seconds));

    private static string Day(MutationRun run) => run.Started.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Count(IEnumerable<RanStep> steps) => $"{steps.Count()}";

    private static string Time(IEnumerable<RanStep> steps, Func<MutationStep, double> seconds) => Breakdown.Time(steps.Sum(ran => seconds(ran.Step)));

    private static string Phases(IEnumerable<RanStep> steps)
    {
        var phases = steps.SelectMany(ran => ran.Step.Phases).GroupBy(phase => phase.Name, phase => phase.Seconds).ToList();
        var all = phases.Sum(phase => phase.Sum());
        return string.Join(", ", phases.OrderByDescending(phase => phase.Sum()).Select(phase => $"{phase.Key} {Math.Round(100 * phase.Sum() / all)}%"));
    }

    private static string Cores(IEnumerable<RanStep> steps)
    {
        var ended = steps.Where(ran => ran.Step.ExitCode is not null).ToList();
        return Tenths(ended.Sum(ran => ran.Step.ProcessorSeconds), ended.Sum(ran => ran.Step.WorkSeconds));
    }

    private static string Load(IEnumerable<RanStep> steps)
        => steps.SelectMany(ran => ran.Step.AtWork).Average(sample => sample.Load) is { } load ? Tenths(load, 1) : unknown;

    private static string Tenths(double sum, double by) => Ratio(sum, by, "0.0");

    private static string Ratio(double sum, double by, string format) => by > 0 ? (sum / by).ToString(format, CultureInfo.InvariantCulture) : unknown;

    private static bool? Mostly(RanStep ran, Func<MachineSample, bool?> state)
    {
        var known = ran.Step.AtWork.Select(state).OfType<bool>().ToList();
        return known.Count == 0 ? null : known.Count(held => held) * 2 > known.Count;
    }

    private static string Said(bool? state, string yes, string no) => state switch { true => yes, false => no, null => unknown };

    private sealed record RanStep(MutationRun Run, MutationStep Step);

    private sealed record FileCost(FileResult Result, double Seconds)
    {
        public static IEnumerable<FileCost> In(MutationStep step)
        {
            Func<FileResult, double> weight = step.Results.Any(result => result.Seconds > 0) ? Measured : Estimated;
            var all = step.Results.Sum(weight);
            return step.Results.Where(result => result.Tested > 0)
                .Select(result => new FileCost(result, step.SecondsIn(PhaseNames.Mutants) * weight(result) / all));
        }

        private static double Measured(FileResult result) => result.Seconds ?? 0;

        private static double Estimated(FileResult result) => result.Tested + result.Tests;
    }
}
