namespace Anichron.Tools.Stryker.Runs;

/// <summary>A command to record as a <see cref="MutationStep"/>, whose parameters its own explain.</summary>
/// <param name="Project">The project it tests or mutates.</param>
/// <param name="Kind">What it does there.</param>
/// <param name="Markers">What its output says about its phases.</param>
internal sealed record RecordedStep(string Project, string Kind, PhaseMarkers Markers)
{
    public string? Whole { get; init; }

    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>The pathspecs of the files it reads.</summary>
    public IReadOnlyList<string> Inputs { get; init; } = [];

    /// <summary>Reads what came of its mutants once it has ended.</summary>
    public Func<IReadOnlyList<FileResult>> Results { get; init; } = () => [];

    /// <summary>Where its output goes when no run is recorded, or <c>null</c> for this process's own.</summary>
    public TextWriter? Unrecorded { get; init; }
}
