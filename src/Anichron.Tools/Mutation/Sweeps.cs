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

/// <summary>The report a sweep of <paramref name="project"/> writes after this was created, among those of earlier ones.</summary>
/// <param name="root">The checkout's top level.</param>
/// <param name="project">The project's folder under <c>src/</c>.</param>
internal sealed class SweepReport(string root, string project)
{
    private readonly HashSet<string> earlier = [.. Reports(root, project)];

    /// <summary>What came of the sweep's mutants, or nothing when it wrote no report.</summary>
    public IReadOnlyList<FileResult> Results()
    {
        if (Reports(root, project).Except(earlier).FirstOrDefault() is not { } path)
            return [];
        var report = StrykerReport.Read(path);
        var testFiles = KillerSets.TestFiles(report, InCheckout);
        return FileResult.Of(report, InCheckout, (_, _) => true, file => KillerSets.Of(file, testFiles));
    }

    private static IEnumerable<string> Reports(string root, string project)
    {
        var output = Path.Combine(root, "src", project, "StrykerOutput");
        return Directory.Exists(output) ? Directory.EnumerateFiles(output, "mutation-report.json", SearchOption.AllDirectories) : [];
    }

    private string InCheckout(string file)
    {
        var path = Path.GetRelativePath(root, file);
        return path.StartsWith("..", StringComparison.Ordinal) ? Path.GetFileName(file) : path;
    }
}
