using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Stryker;

/// <summary>Stryker reports for the tests, built in code.</summary>
internal static class StrykerReports
{
    /// <summary>A report of one file, <c>Example.cs</c>, whose mutants have <paramref name="statuses"/>, ids from 1.</summary>
    /// <param name="statuses">Each mutant's status.</param>
    public static JsonObject Of(params string[] statuses)
        => new()
        {
            ["schemaVersion"] = "2",
            ["thresholds"] = new JsonObject { ["high"] = 80, ["low"] = 42, ["break"] = 100 },
            ["files"] = new JsonObject { ["Example.cs"] = File(statuses) },
        };

    /// <summary>A file whose mutants have <paramref name="statuses"/>, ids and lines from 1.</summary>
    /// <param name="statuses">Each mutant's status.</param>
    public static JsonObject File(params string[] statuses)
        => new()
        {
            ["language"] = "cs",
            ["mutants"] = new JsonArray([.. statuses.Select((status, index) => new JsonObject
            {
                ["id"] = $"{index + 1}",
                ["status"] = status,
                ["mutatorName"] = "Boolean mutation",
                ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = index + 1 } },
            })]),
        };

    /// <summary><paramref name="count"/> times <paramref name="status"/>.</summary>
    /// <param name="status">The status.</param>
    /// <param name="count">How many.</param>
    public static string[] Times(this string status, int count) => [.. Enumerable.Repeat(status, count)];
}
