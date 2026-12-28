using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

/// <summary>A mutant of a report.</summary>
/// <param name="File">Its file, as the report names it.</param>
/// <param name="Mutant">Its object.</param>
internal sealed record ReportedMutant(string File, JsonNode Mutant)
{
    /// <summary>Its status.</summary>
    public string Status => StrykerReport.Status(Mutant);

    /// <summary>Its file and line.</summary>
    public string Place => $"{File}:{Mutant["location"]!["start"]!["line"]}";

    /// <summary>The first line of its status's reason, if it gives one.</summary>
    public string? Reason => Mutant["statusReason"]?.GetValue<string>().Split('\n')[0];

    /// <summary>The mutant as a refusal names it: place, mutator and reason.</summary>
    public string Named => $"{Place} {Mutant["mutatorName"]}: {Reason ?? "no reason given"}";
}

/// <summary>A Stryker JSON report (schema version 2), read from <see cref="Path"/>.</summary>
/// <param name="Path">Where it was read from.</param>
/// <param name="Json">The report.</param>
internal sealed record StrykerReport(string Path, JsonObject Json)
{
    /// <summary>Reads the report at <paramref name="path"/>.</summary>
    /// <param name="path">The report's path.</param>
    /// <exception cref="ToolStopException">It is missing, or not a Stryker report.</exception>
    public static StrykerReport Read(string path)
    {
        if (!File.Exists(path))
            throw new ToolStopException($"report not found: {path}");
        JsonNode? json;
        try
        {
            json = JsonNode.Parse(File.ReadAllText(path));
        }
        catch (JsonException error)
        {
            throw new ToolStopException($"{path} is not JSON: {error.Message}");
        }

        return json is JsonObject { } report && report["files"] is JsonObject files
            && files.All(file => file.Value?["mutants"] is JsonArray mutants && mutants.All(mutant => mutant?["status"] is JsonValue))
            ? new StrykerReport(path, report)
            : throw new ToolStopException($"{path} is not a Stryker report: every file needs mutants, each with a status");
    }

    /// <summary>Each file's path and its object.</summary>
    public IEnumerable<KeyValuePair<string, JsonNode?>> Files => Json["files"]!.AsObject();

    /// <summary>The object of the file at <paramref name="path"/>, or <c>null</c> when the report does not list it.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    public JsonNode? FileAt(string path) => Files.FirstOrDefault(file => file.Key.EndsWith($"/{path}", StringComparison.Ordinal)).Value;

    /// <summary>
    /// Whether the mutate filter left <paramref name="file"/> out. Stryker gives such a file a source text that says so and
    /// no mutants, but one directly in the project's folder keeps its mutants, ignored for the filter's reason or another.
    /// </summary>
    /// <param name="file">A file's object.</param>
    public static bool IsLeftOut(JsonNode file)
        => file["source"]?.ToString() == "File ignored by mutate filter"
            || Mutants(file).Any(mutant => mutant["statusReason"]?.ToString() == "Removed by mutate filter");

    /// <summary>Whether the run tested any mutant of <paramref name="file"/>.</summary>
    /// <param name="file">A file's object.</param>
    public static bool IsTested(JsonNode file) => Mutants(file).Any(mutant => !Tally.IsUntested(Status(mutant)));

    /// <summary>Every file's mutants.</summary>
    public IEnumerable<ReportedMutant> AllMutants
        => Files.SelectMany(file => Mutants(file.Value).Select(mutant => new ReportedMutant(file.Key, mutant)));

    /// <summary>Every mutant's status, keyed by <c>&lt;file&gt;#&lt;id&gt;</c>.</summary>
    public IReadOnlyDictionary<string, string> Statuses
        => Files.SelectMany(file => Mutants(file.Value).Select(mutant => (Key: $"{file.Key}#{mutant["id"]}", Status: Status(mutant))))
            .ToDictionary(mutant => mutant.Key, mutant => mutant.Status, StringComparer.Ordinal);

    /// <summary>The mutants of <paramref name="file"/>.</summary>
    /// <param name="file">A file's object.</param>
    public static IEnumerable<JsonNode> Mutants(JsonNode? file) => file!["mutants"]!.AsArray().Select(mutant => mutant!);

    /// <summary>The status of <paramref name="mutant"/>.</summary>
    /// <param name="mutant">A mutant's object.</param>
    public static string Status(JsonNode mutant) => mutant["status"]!.ToString();
}
