using Anichron.Tools.Stryker;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Mutation;

/// <summary>What the commands of a run print when a phase starts.</summary>
internal static class SweepPhases
{
    public static PhaseMarkers UnitTests => new(PhaseNames.Build, [("Running tests from ", PhaseNames.Tests)]);

    /// <summary><c>scripts/stryker-sweep.sh</c>'s; its initial test run takes in compiling the mutants.</summary>
    public static PhaseMarkers Stryker => new(
        PhaseNames.Analysis,
        [
            ("Building solution ", PhaseNames.Build),
            ("Initial test run started", PhaseNames.InitialRun),
            ("Capture mutant coverage", PhaseNames.Coverage),
            ("total mutants will be tested", PhaseNames.Mutants),
        ]);
}

/// <summary>The report a sweep writes.</summary>
/// <param name="root">The checkout's top level.</param>
/// <param name="folder">The sweep's report folder.</param>
internal sealed class SweepReport(string root, string folder)
{
    private readonly string report = Path.Combine(folder, "reports", "mutation-report.json");

    /// <summary>What came of the sweep's mutants, or nothing when it wrote no report.</summary>
    public IReadOnlyList<FileResult> Results()
        => File.Exists(report) ? FileResult.Of(StrykerReport.Read(report), InCheckout, (_, _) => true) : [];

    private string InCheckout(string file)
    {
        var path = Path.GetRelativePath(root, file);
        return path.StartsWith("..", StringComparison.Ordinal) ? Path.GetFileName(file) : path;
    }
}
