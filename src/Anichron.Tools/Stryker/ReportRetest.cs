using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

/// <summary>A mutant that was tested once more, with its new result.</summary>
/// <param name="File">Its file, as the report names it.</param>
/// <param name="Mutant">Its object in the spliced report.</param>
internal sealed record RetestedMutant(string File, JsonNode Mutant);

/// <summary>
/// The retest of a backend run's errored mutants (<see cref="Tally.IsErrored"/>): one more Stryker.NET run over their
/// spans alone, whose results replace theirs. <c>scripts/stryker-sweep.sh</c> runs it.
/// </summary>
internal static class ReportRetest
{
    /// <summary>
    /// The arguments of the retest: <paramref name="run"/>'s without what narrows it (<c>-m</c>, <c>--mutate</c>,
    /// <c>--since</c>) and without its <c>--output</c>, and one <c>-m</c> per span that errored in
    /// <paramref name="report"/>. Stryker tests every mutant inside a span.
    /// </summary>
    /// <param name="report">The run's report.</param>
    /// <param name="run">The run's arguments.</param>
    /// <exception cref="ToolStopException">No mutant errored, or a source file is missing.</exception>
    public static IReadOnlyList<string> Arguments(StrykerReport report, IReadOnlyList<string> run)
    {
        var spans = Errored(report).Select(errored => Span(errored.File, errored.Mutant["location"]!)).Distinct().ToList();
        return spans.Count > 0
            ? [.. Unnarrowed(run), .. spans.SelectMany(span => new[] { "-m", span })]
            : throw new ToolStopException($"{report.Path} has no errored mutant to retest");
    }

    /// <summary>
    /// Replaces each errored mutant of <paramref name="first"/>, in place, with its result in <paramref name="retest"/>,
    /// found by file, location, mutator and replacement; its id stays. Every other mutant keeps its result.
    /// </summary>
    /// <param name="first">The run's report.</param>
    /// <param name="retest">The retest's report.</param>
    /// <exception cref="ToolStopException">
    /// An errored mutant has no single tested result in the retest, or a test id has two names across the reports.
    /// <paramref name="first"/> is unchanged.
    /// </exception>
    public static IReadOnlyList<RetestedMutant> Splice(StrykerReport first, StrykerReport retest)
    {
        var renamed = ReportJoin.RenamedTests([first, retest]);
        if (renamed.Count > 0)
            throw Refused($"test id {string.Join(", ", renamed)} has more than one name");

        var results = MutantsOf(retest)
            .Where(result => IsResult(StrykerReport.Status(result.Mutant)))
            .ToLookup(Key, result => result.Mutant);
        var errored = Errored(first).ToList();
        var unmatched = errored.Where(mutant => results[Key(mutant)].Count() != 1).ToList();
        if (unmatched.Count > 0)
        {
            throw Refused(
                $"it has no single result for\n{string.Join('\n', unmatched.Select(mutant => $"  {Tally.Named(mutant.File, mutant.Mutant)}"))}");
        }

        return [.. errored.Select(mutant =>
        {
            var result = results[Key(mutant)].Single().DeepClone();
            result["id"] = mutant.Mutant["id"]!.DeepClone();
            mutant.Mutant.ReplaceWith(result);
            return new RetestedMutant(mutant.File, result);
        })];
    }

    private static ToolStopException Refused(string reason) => new($"retest refused: {reason}");

    private static bool IsResult(string status) => Tally.IsValid(status) || Tally.IsErrored(status);

    private static IEnumerable<RetestedMutant> MutantsOf(StrykerReport report)
        => report.Files.SelectMany(file => StrykerReport.Mutants(file.Value).Select(mutant => new RetestedMutant(file.Key, mutant)));

    private static IEnumerable<RetestedMutant> Errored(StrykerReport report)
        => MutantsOf(report).Where(mutant => Tally.IsErrored(StrykerReport.Status(mutant.Mutant)));

    private static (string File, string Location, string Mutator, string Replacement) Key(RetestedMutant mutant)
        => (mutant.File, mutant.Mutant["location"]!.ToJsonString(), mutant.Mutant["mutatorName"]!.ToString(), mutant.Mutant["replacement"]!.ToString());

    private static IEnumerable<string> Unnarrowed(IEnumerable<string> run)
    {
        using var arguments = run.GetEnumerator();
        while (arguments.MoveNext())
        {
            if (arguments.Current is "-m" or "--mutate" or "--output")
                arguments.MoveNext();
            else if (arguments.Current != "--since" && !arguments.Current.StartsWith("--since:", StringComparison.Ordinal))
                yield return arguments.Current;
        }
    }

    private static string Span(string file, JsonNode location)
    {
        if (!File.Exists(file))
            throw new ToolStopException($"source file not found: {file}; a retest needs the checkout the report was made in");
        var lines = File.ReadAllText(file).Split('\n');
        return $"{file}{{{Offset(lines, location["start"]!)}..{Offset(lines, location["end"]!)}}}";
    }

    /// <summary>The character offset of <paramref name="position"/>, whose line and column count from 1.</summary>
    /// <param name="lines">The file's lines.</param>
    /// <param name="position">A location's start or end.</param>
    private static int Offset(string[] lines, JsonNode position)
        => lines.Take(position["line"]!.GetValue<int>() - 1).Sum(line => line.Length + 1) + position["column"]!.GetValue<int>() - 1;
}
