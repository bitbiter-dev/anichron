using System.Text.Json.Serialization;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>One local mutation run, as its record keeps it.</summary>
/// <param name="Stack">The mutation tool that ran: <see cref="Backend"/> or <see cref="Ui"/>.</param>
/// <param name="Started">When, in UTC.</param>
/// <param name="Branch">The branch, or <c>null</c> on a detached HEAD.</param>
/// <param name="Commit">HEAD's sha.</param>
/// <param name="Power">The machine's power mode, or <c>null</c> when it tells none.</param>
/// <param name="Seconds">How long it has run.</param>
/// <param name="ExitCode">Its exit code, <see cref="Failed"/> when an error without one ended it, or <c>null</c> when a signal stopped it.</param>
/// <param name="Steps">What it ran, in order.</param>
internal sealed record MutationRun(
    string Stack, DateTimeOffset Started, string? Branch, string Commit, string? Power, double Seconds, int? ExitCode, IReadOnlyList<MutationStep> Steps)
{
    public const string Backend = "backend";
    public const string Ui = "ui";

    /// <summary>The exit code of a run or step that ended in an error without one of its own.</summary>
    public const int Failed = 1;
}

/// <summary>One command of a run. Its files are relative to the checkout.</summary>
/// <param name="Project">The project it tests or mutates.</param>
/// <param name="Kind"><see cref="UnitTests"/>, <see cref="Mutation"/> or <see cref="Rerun"/>.</param>
/// <param name="Whole">Why it mutates the whole project, or <c>null</c> when it does not.</param>
/// <param name="Files">The files it was scoped to.</param>
/// <param name="Inputs">A fingerprint of the files it is built from and its scope, or <c>null</c> when it could not be taken, or changed while the step waited or ran.</param>
/// <param name="Phases">Where its time went.</param>
/// <param name="ProcessorSeconds">The processor time of the processes it started, on every core; build servers that outlive it are not in it, nor those a stopped step left running.</param>
/// <param name="Machine">The machine's state while it ran.</param>
/// <param name="Results">What came of its mutants, by file.</param>
/// <param name="ExitCode">Its exit code, <see cref="MutationRun.Failed"/> when an error without one ended it, or <c>null</c> when a signal stopped it.</param>
internal sealed record MutationStep(
    string Project,
    string Kind,
    string? Whole,
    IReadOnlyList<string> Files,
    string? Inputs,
    IReadOnlyList<Phase> Phases,
    double ProcessorSeconds,
    IReadOnlyList<MachineSample> Machine,
    IReadOnlyList<FileResult> Results,
    int? ExitCode)
{
    public const string UnitTests = "unit tests";
    public const string Mutation = "mutation";
    public const string Rerun = "re-run";

    /// <summary>The <see cref="Whole"/> of a run asked to mutate everything.</summary>
    public const string AskedForAll = "asked for with --all";

    /// <summary>The <see cref="Whole"/> of an incremental run with nothing to start from.</summary>
    public const string NoBaseline = "no baseline to start from";

    [JsonIgnore]
    public double Seconds => Phases.Sum(phase => phase.Seconds);

    /// <summary>How many mutants it tested.</summary>
    [JsonIgnore]
    public int Tested => Results.Sum(file => file.Tested);

    /// <summary>The highest thermal pressure while it ran, or <c>null</c> when none was read.</summary>
    [JsonIgnore]
    public string? Hottest => Machine.Select(sample => sample.Thermal).OfType<string>().MaxBy(Runs.Machine.ThermalLevels.IndexOf);

    /// <summary>Its seconds without the wait for the heavy lock.</summary>
    [JsonIgnore]
    public double WorkSeconds => Seconds - SecondsIn(PhaseNames.LockWait);

    /// <summary>The machine's state after the wait for the heavy lock.</summary>
    [JsonIgnore]
    public IEnumerable<MachineSample> AtWork => Machine.Where(sample => sample.At > SecondsIn(PhaseNames.LockWait));

    /// <summary>The seconds it spent in <paramref name="phase"/>.</summary>
    /// <param name="phase">One of <see cref="PhaseNames"/>.</param>
    public double SecondsIn(string phase) => Phases.Where(spent => spent.Name == phase).Sum(spent => spent.Seconds);
}

/// <summary>The time a step spent in one of <see cref="PhaseNames"/>.</summary>
/// <param name="Name">The phase.</param>
/// <param name="Seconds">Its seconds.</param>
internal sealed record Phase(string Name, double Seconds);

/// <summary>The machine's state at one moment of a step; <c>null</c> for what it does not tell.</summary>
/// <param name="At">The seconds since the step started.</param>
/// <param name="Thermal">The thermal pressure, one of <see cref="Machine.ThermalLevels"/>.</param>
/// <param name="Load">The load average of the last minute.</param>
/// <param name="Others">How many other commands held or awaited the heavy lock.</param>
internal sealed record MachineSample(double At, string? Thermal, double? Load, int? Others);
