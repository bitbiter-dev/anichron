using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

internal static class HandsOnFixture
{
    /// <summary>
    /// Two areas on two devices: a setup and reset, a command, a wait, a device filter, a check never asked and two
    /// conditions no check needs.
    /// </summary>
    public static ChecklistFiles Files() => new(
        JsonNode.Parse(index)!,
        new() { ["session"] = JsonNode.Parse(session), ["home"] = JsonNode.Parse(home) });

    /// <summary>A step on the phone with one check that isn't blocking.</summary>
    /// <param name="id">The check's id.</param>
    /// <param name="action">The action.</param>
    /// <param name="see">The expectation.</param>
    /// <param name="needs">The condition the check needs.</param>
    public static JsonNode Step(string id, string action = "Do new.", string see = "New.", string? needs = null)
        => new JsonObject { ["do"] = action, ["devices"] = new JsonArray("phone"), ["blocking"] = false, ["checks"] = new JsonArray(Check(id, see, needs)) };

    /// <summary>A check that takes its devices and blocking from its step.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="see">The expectation.</param>
    /// <param name="needs">The condition it needs.</param>
    public static JsonNode Check(string id, string see = "New.", string? needs = null)
    {
        var check = new JsonObject { ["id"] = id, ["see"] = see };
        if (needs is not null)
            check["needs"] = needs;
        return check;
    }

    /// <summary>The text of an unfinished run's report on the phone.</summary>
    /// <param name="scope">Its scope's name.</param>
    /// <param name="results">Its results, comma-separated.</param>
    /// <param name="day">The day of January 2026 it started on.</param>
    /// <param name="build">The build it started on.</param>
    /// <param name="areas">The ids of its picked areas, a JSON list; none for every area.</param>
    public static string Unfinished(string scope = "all", string results = "", string day = "01", string build = "null", string? areas = null)
        => $$"""{"device":"phone","scope":"{{scope}}","build":{{build}},"started":"2026-01-{{day}}T00:00:00Z","finished":null,"results":[{{results}}]{{(areas is null ? "" : $",\"areas\":{areas}")}}}""";

    private const string index = /*lang=json,strict*/ """
        {
          "devices": { "phone": "Phone", "laptop": "Laptop" },
          "groups": { "both": ["phone", "laptop"] },
          "conditions": [
            { "id": "reduce-motion", "name": "Reduce Motion", "set": "Turn Reduce Motion on.", "unset": "Turn Reduce Motion off." },
            { "id": "dark", "name": "Dark appearance", "set": "Set the device to dark.", "unset": "Set the device to light." }
          ],
          "areas": ["session", "home"]
        }
        """;

    private const string session = /*lang=json,strict*/ """
        {
          "id": "session",
          "name": "Session",
          "summary": "Signing in and out.",
          "startIn": "Signed out",
          "tapAround": "Sign in and out.",
          "setup": [["fast"]],
          "reset": [["normal"], ["unlock"]],
          "steps": [
            { "do": "Do A.", "command": ["expire-session", "mira"], "checks": [{ "id": "session.a", "see": "Check A.", "devices": ["both"], "blocking": true, "refs": ["#1"] }] },
            { "do": "Do B.", "wait": 3, "checks": [{ "id": "session.b", "see": "Check B.", "devices": ["phone"], "blocking": false }] },
            { "do": "Do C.", "checks": [{ "id": "session.c", "see": "Check C.", "devices": ["laptop"], "blocking": true }] },
            { "do": "Do D.", "checks": [{ "id": "session.d", "see": "Check D.", "devices": ["phone"], "blocking": true, "notCovered": "takes hours" }] }
          ]
        }
        """;

    private const string home = /*lang=json,strict*/ """
        {
          "id": "home",
          "name": "Home",
          "summary": "Home's cards.",
          "startIn": "Signed in, on Home",
          "tapAround": "Scroll.",
          "steps": [
            { "do": "Do home A.", "checks": [{ "id": "home.a", "see": "Home A.", "devices": ["both"], "blocking": false, "refs": ["#2", "#3"] }] },
            { "do": "Do home B.", "checks": [{ "id": "home.b", "see": "Home B.", "devices": ["phone"], "blocking": true }] }
          ]
        }
        """;
}

/// <summary>An index and its area files, to change before they are written or validated.</summary>
/// <param name="Index">The index.</param>
/// <param name="Areas">Each area file, by its name without its extension.</param>
internal sealed record ChecklistFiles(JsonNode Index, Dictionary<string, JsonNode?> Areas)
{
    public JsonArray StepsOf(string area) => Areas[area]!["steps"]!.AsArray();

    /// <summary>The first check of one of an area's steps.</summary>
    /// <param name="area">The area.</param>
    /// <param name="step">The step's index.</param>
    public JsonNode CheckOf(string area, int step) => StepsOf(area)[step]!["checks"]![0]!;

    /// <summary>The files as <paramref name="commit"/> holds them.</summary>
    /// <param name="commit">The commit.</param>
    public CommittedChecks AtCommit(string commit)
        => new(commit, Index.ToJsonString(), Areas.ToDictionary(area => area.Key, area => area.Value!.ToJsonString()));

    /// <summary>Writes the files and returns the index's path.</summary>
    /// <param name="folder">The folder they go in.</param>
    public string WriteTo(string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "areas"));
        foreach (var (name, area) in Areas)
            File.WriteAllText(Path.Combine(folder, "areas", $"{name}.json"), area?.ToJsonString() ?? "null");
        var path = Path.Combine(folder, "checks.json");
        File.WriteAllText(path, Index.ToJsonString());
        return path;
    }
}
