using Anichron.Tools.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// A StrykerJS <c>Timeout</c> whose <c>statusReason</c> is not the hit limit's (<c>GLOSSARY.md</c>, "Wall-clock
/// timeout").
/// </summary>
/// <param name="File">The file, as the report names it.</param>
/// <param name="Location">The mutant's location in the report: lines and columns from 1, the end column after it.</param>
internal sealed record WallClockTimeout(string File, JsonNode Location)
{
    private const string hitLimit = "Hit limit reached (";

    /// <summary>The mutant as <c>file:line:column</c>.</summary>
    public string Name => $"{File}:{Position("start", 0)}";

    /// <summary>
    /// The mutant's <c>--mutate</c> range, exactly its location: StrykerJS reads a range's columns from 0, its lines
    /// from 1.
    /// </summary>
    public string Span => $"{File}:{Position("start", 1)}-{Position("end", 1)}";

    /// <summary>Whether a run of <see cref="Span"/> mutates <paramref name="mutant"/>: it lies within the location.</summary>
    /// <param name="file">The mutant's file, as the report names it.</param>
    /// <param name="mutant">The mutant's object.</param>
    public bool Covers(string file, JsonNode mutant)
        => file == File && At(mutant["location"]!, "start").CompareTo(At(Location, "start")) >= 0 && At(mutant["location"]!, "end").CompareTo(At(Location, "end")) <= 0;

    private static (int Line, int Column) At(JsonNode location, string end)
        => (location[end]!["line"]!.GetValue<int>(), location[end]!["column"]!.GetValue<int>());

    /// <summary>The wall-clock timeouts of <paramref name="report"/> in the files <paramref name="owns"/> takes.</summary>
    /// <param name="report">The report.</param>
    /// <param name="owns">Whether a file's timeouts are wanted.</param>
    public static IReadOnlyList<WallClockTimeout> In(StrykerReport report, Func<string, bool> owns)
        => [.. report.Files.Where(file => owns(file.Key))
            .SelectMany(file => StrykerReport.Mutants(file.Value).Where(Is).Select(mutant => new WallClockTimeout(file.Key, mutant["location"]!)))];

    /// <summary>The wall-clock timeouts of every file of <paramref name="report"/>.</summary>
    /// <param name="report">The report.</param>
    public static IReadOnlyList<WallClockTimeout> In(StrykerReport report) => In(report, _ => true);

    /// <summary>Each of <paramref name="timeouts"/>' <see cref="Name"/>, space-separated.</summary>
    /// <param name="timeouts">The timeouts.</param>
    public static string Names(IEnumerable<WallClockTimeout> timeouts) => string.Join(' ', timeouts.Select(timeout => timeout.Name));

    /// <summary>Whether <paramref name="mutant"/> is one.</summary>
    /// <param name="mutant">A mutant's object.</param>
    public static bool Is(JsonNode mutant)
        => StrykerReport.Status(mutant) == "Timeout" && mutant["statusReason"]?.GetValue<string>().StartsWith(hitLimit, StringComparison.Ordinal) != true;

    private string Position(string end, int shift) => $"{Location[end]!["line"]}:{Location[end]!["column"]!.GetValue<int>() - shift}";
}
