namespace Anichron.Tools.Stryker.Runs;

/// <summary>What a run says of its own record at its end.</summary>
internal static class Breakdown
{
    /// <summary>A line for <paramref name="run"/>, one for each of its steps, and where the other runs are.</summary>
    /// <param name="run">The run.</param>
    public static IEnumerable<string> Of(MutationRun run)
        => [$"== this run: {Time(run.Seconds)}", .. run.Steps.Select(Line), "every recorded run: scripts/mutation-runs.sh"];

    /// <summary>Whole minutes and seconds.</summary>
    /// <param name="seconds">The time.</param>
    public static string Time(double seconds)
    {
        var whole = (int)Math.Round(seconds);
        return $"{whole / 60}m {whole % 60:00}s";
    }

    private static string Line(MutationStep step)
    {
        var phases = string.Join(", ", step.Phases.Select(phase => $"{phase.Name} {Time(phase.Seconds)}"));
        var tested = step.Kind == MutationStep.UnitTests ? "" : $", mutants tested: {step.Tested}";
        var hottest = step.Hottest is { } level ? $", thermal pressure up to {level}" : "";
        return $"{step.Project} {step.Kind}: {Time(step.Seconds)} ({phases}){tested}{hottest}";
    }
}
