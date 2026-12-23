using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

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
