using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>A file, the mutants a run is estimated to re-test in it, and what they weigh.</summary>
/// <param name="Path">The file, relative to the UI.</param>
/// <param name="Estimate">The re-tests.</param>
/// <param name="Weight">What they take to run, in tests (<see cref="Estimates.MutantRunCost"/>).</param>
internal sealed record FileEstimate(string Path, int Estimate, int Weight)
{
    /// <summary>A file of re-tests with no test runs recorded, each weighing a mutant run's fixed cost.</summary>
    /// <param name="path">The file, relative to the UI.</param>
    /// <param name="estimate">The re-tests.</param>
    public FileEstimate(string path, int estimate)
        : this(path, estimate, estimate * Estimates.MutantRunCost)
    {
    }
}

/// <summary>
/// Estimates a run's re-tests from the baseline it starts from, by the rules of StrykerJS's incremental differ
/// (<c>@stryker-mutator/core</c>'s <c>incremental-differ.js</c>), test by test and without running one.
/// </summary>
internal static class Estimates
{
    /// <summary>The fixed cost of one mutant run beyond its tests, in tests' worth.</summary>
    public const int MutantRunCost = 50;

    /// <summary>How far from what a run re-tested its estimate may land, as a share of the re-tests.</summary>
    public const double Tolerance = 0.25;

    /// <summary>Whether <paramref name="estimate"/> lands within <see cref="Tolerance"/> of <paramref name="reTested"/>.</summary>
    /// <param name="estimate">The estimated re-tests.</param>
    /// <param name="reTested">What the run re-tested.</param>
    public static bool IsNear(int estimate, int reTested)
        => estimate >= (int)(reTested * (1 - Tolerance)) && estimate <= (int)(reTested * (1 + Tolerance));

    /// <summary>
    /// Each candidate's mutants that a run re-tests, never an ignored one: those on <paramref name="lines"/>; a killed one
    /// when none of its killers is a known, unchanged test; any other when a test that covered or killed it changed.
    /// A test spans from its start line to the next test's start line in its file, or the whole file without a location;
    /// it changed when <paramref name="testLines"/> touch that span. Files with none are left out. A mutant weighs the
    /// test runs the baseline recorded for it (<c>testsCompleted</c>, none where absent) plus <see cref="MutantRunCost"/>.
    /// Only the baseline's tests and mutants are known: a new test counts only through the span of a test it lands in,
    /// and a new mutant only through a baseline mutant on its changed lines.
    /// </summary>
    /// <param name="baseline">The incremental report.</param>
    /// <param name="candidates">The files to estimate, relative to the UI.</param>
    /// <param name="lines">Each candidate's changed lines of the baseline's source.</param>
    /// <param name="testLines">Each test file's changed lines of the baseline's source.</param>
    public static IReadOnlyList<FileEstimate> Of(
        JsonObject baseline,
        IEnumerable<string> candidates,
        IReadOnlyDictionary<string, IReadOnlyList<LineRange>> lines,
        IReadOnlyDictionary<string, IReadOnlyList<LineRange>> testLines)
    {
        var changed = TestChanges(baseline, testLines);
        var files = baseline["files"]!.AsObject();
        return
        [
            .. candidates
                .Select(path => (Path: path, ReTested: Mutants(files[path]).Where(mutant =>
                    ReTested(mutant, lines.GetValueOrDefault(path, []), changed)).ToList()))
                .Where(file => file.ReTested.Count > 0)
                .Select(file => new FileEstimate(file.Path, file.ReTested.Count, file.ReTested.Sum(RunWeight))),
        ];
    }

    /// <summary>
    /// Every mutant of each file the baseline lacks, which a run tests in full: its lines at the baseline's mutants per
    /// measured source line, or one a line when nothing was measured. Files with none are left out.
    /// </summary>
    /// <param name="baseline">The incremental report.</param>
    /// <param name="lines">Each file's line count, relative to the UI.</param>
    public static IEnumerable<FileEstimate> Added(JsonObject baseline, IReadOnlyDictionary<string, int> lines)
    {
        var measured = baseline["files"]!.AsObject().Select(file => file.Value).Where(file => Source(file) is not null).ToList();
        var mutants = measured.Sum(file => Mutants(file).Count());
        var sourceLines = measured.Sum(file => Lines(Source(file)!));
        return lines
            .Select(file => new FileEstimate(file.Key, sourceLines == 0 ? file.Value : file.Value * mutants / sourceLines))
            .Where(file => file.Estimate > 0);
    }

    /// <summary>The source <paramref name="file"/> was measured on, or <c>null</c> when it holds no text.</summary>
    /// <param name="file">A file of the incremental report.</param>
    public static string? Source(JsonNode? file)
        => file?["source"] is JsonValue value && value.TryGetValue<string>(out var source) ? source : null;

    /// <summary>The lines of <paramref name="text"/>: its line feeds.</summary>
    /// <param name="text">The text.</param>
    public static int Lines(string text) => text.Count(c => c == '\n');

    private static bool ReTested(JsonNode mutant, IReadOnlyList<LineRange> lines, Dictionary<string, bool> changed)
        => mutant["status"]?.GetValue<string>() switch
        {
            "Ignored" => false,
            _ when lines.Any(range => Within(mutant, range)) => true,
            "Killed" => !Ids(mutant["killedBy"]).Any(test => changed.TryGetValue(test, out var touched) && !touched),
            _ => Ids(mutant["coveredBy"]).Concat(Ids(mutant["killedBy"])).Any(test => changed.GetValueOrDefault(test)),
        };

    private static Dictionary<string, bool> TestChanges(JsonObject baseline, IReadOnlyDictionary<string, IReadOnlyList<LineRange>> testLines)
    {
        var changed = new Dictionary<string, bool>();
        foreach (var (path, file) in baseline["testFiles"]?.AsObject() ?? [])
        {
            var ranges = testLines.GetValueOrDefault(path, []);
            var tests = Array(file?["tests"]).OfType<JsonNode>().ToList();
            var starts = tests.Select(Start).OfType<int>().ToList();
            foreach (var test in tests)
            {
                var span = Start(test) is { } start
                    ? new LineRange(start, starts.Where(next => next > start).DefaultIfEmpty(int.MaxValue).Min())
                    : LineRange.Whole;
                changed[test["id"]!.GetValue<string>()] = ranges.Any(range => range.From <= span.To && range.To >= span.From);
            }
        }

        return changed;
    }

    private static int RunWeight(JsonNode mutant) => (mutant["testsCompleted"]?.GetValue<int>() ?? 0) + MutantRunCost;

    private static int? Start(JsonNode test) => test["location"]?["start"]?["line"]?.GetValue<int>();

    private static IEnumerable<JsonNode> Mutants(JsonNode? file) => Array(file?["mutants"]).OfType<JsonNode>();

    private static IEnumerable<string> Ids(JsonNode? tests) => Array(tests).Select(test => test!.GetValue<string>());

    private static bool Within(JsonNode mutant, LineRange range)
        => (mutant["location"]?["start"]?["line"]?.GetValue<int>() ?? 0) <= range.To
            && (mutant["location"]?["end"]?["line"]?.GetValue<int>() ?? int.MaxValue) >= range.From;

    private static JsonArray Array(JsonNode? node) => node as JsonArray ?? [];
}
