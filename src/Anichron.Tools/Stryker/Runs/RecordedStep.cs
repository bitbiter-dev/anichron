using Anichron.Tools.Processes;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>A command to record as a <see cref="MutationStep"/>, whose parameters its own explain.</summary>
/// <param name="Project">The project it tests or mutates.</param>
/// <param name="Kind">What it does there.</param>
/// <param name="Markers">What its output says about its phases.</param>
internal sealed record RecordedStep(string Project, string Kind, PhaseMarkers Markers)
{
    public string? Whole { get; init; }

    /// <summary>How long it holds the heavy lock.</summary>
    public TurnKind Turn => Whole is null ? TurnKind.Short : TurnKind.Sweep;

    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Lists the pathspecs of the files it is built from, before it starts.</summary>
    public Func<IReadOnlyList<string>> Inputs { get; init; } = () => [];

    /// <summary>Lists the pathspecs whose files its <see cref="MutationStep.Uncommitted"/> names, before it starts, or <c>null</c> to name none.</summary>
    public Func<IReadOnlyList<string>>? Compared { get; init; }

    /// <summary>Called before it starts; what it returns reads what came of its mutants once it has ended.</summary>
    public Func<Func<IReadOnlyList<FileResult>>> Results { get; init; } = () => () => [];

    /// <summary>Where its output goes when no run is recorded, or <c>null</c> for this process's own.</summary>
    public TextWriter? Unrecorded { get; init; }
}
