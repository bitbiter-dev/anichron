using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

internal static class HandsOnFixture
{
    /// <summary>Two areas on two devices: a setup and reset, a command, a wait, a device filter and a check never asked.</summary>
    public static JsonNode Checks() => JsonNode.Parse(Text)!;

    /// <summary>The text of an unfinished run's report on the phone.</summary>
    /// <param name="scope">Its scope's name.</param>
    /// <param name="results">Its results, comma-separated.</param>
    /// <param name="day">The day of January 2026 it started on.</param>
    /// <param name="build">The build it started on.</param>
    /// <param name="areas">The ids of its picked areas, a JSON list; none for every area.</param>
    public static string Unfinished(string scope = "all", string results = "", string day = "01", string build = "null", string? areas = null)
        => $$"""{"device":"phone","scope":"{{scope}}","build":{{build}},"started":"2026-01-{{day}}T00:00:00Z","finished":null,"results":[{{results}}]{{(areas is null ? "" : $",\"areas\":{areas}")}}}""";

    public const string Text = /*lang=json,strict*/ """
        {
          "devices": { "phone": "Phone", "laptop": "Laptop" },
          "areas": [
            {
              "id": "session",
              "name": "Session",
              "summary": "Signing in and out.",
              "startIn": "Signed out",
              "tapAround": "Sign in and out.",
              "setup": [["fast"]],
              "reset": [["normal"], ["unlock"]],
              "checks": [
                { "id": "session.a", "text": "Check A", "devices": ["phone", "laptop"], "blocking": true, "refs": ["#1"], "command": ["expire-session", "mira"] },
                { "id": "session.b", "text": "Check B", "devices": ["phone"], "blocking": false, "refs": [], "wait": 3 },
                { "id": "session.c", "text": "Check C", "devices": ["laptop"], "blocking": true, "refs": [] },
                { "id": "session.d", "text": "Check D", "devices": ["phone"], "blocking": true, "refs": [], "notCovered": "takes hours" }
              ]
            },
            {
              "id": "home",
              "name": "Home",
              "summary": "Home's cards.",
              "startIn": "Signed in, on Home",
              "tapAround": "Scroll.",
              "checks": [
                { "id": "home.a", "text": "Home A", "devices": ["phone", "laptop"], "blocking": false, "refs": ["#2", "#3"] },
                { "id": "home.b", "text": "Home B", "devices": ["phone"], "blocking": true, "refs": [] }
              ]
            }
          ]
        }
        """;
}
