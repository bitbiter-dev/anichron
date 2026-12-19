using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>
/// The estimate against pull request runs StrykerJS recorded: each <c>RecordedRuns/pr-*.json</c> holds the run's seed
/// (each file's line count and mutants as start line, end line, killers, and the status and coverers of one not
/// killed; each test file's tests as id and start line), the lines its run changed, the line counts of the files the
/// seed lacked, and the CI run it came from. The re-tests are what its shards logged
/// (<c>Result: … mutant result(s) are reused</c>), the ignored mutants among them, which the estimate leaves out.
/// </summary>
public sealed class RecordedRunsTests
{
    /// <summary>How far from the recorded re-tests an estimate may land, as a share of them.</summary>
    private const double Tolerance = 0.25;

    [Theory]
    [InlineData(1056, 489)]
    [InlineData(1113, 206)]
    [InlineData(1092, 158)]
    public void TheEstimate_LandsNearWhatStrykerReTested(int pr, int retested)
    {
        var run = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "UiMutation", "RecordedRuns", $"pr-{pr}.json")))!.AsObject();
        var files = run["files"]!.AsObject();
        var baseline = new JsonObject
        {
            ["files"] = new JsonObject(files.Select(file => KeyValuePair.Create(file.Key, (JsonNode?)new JsonObject
            {
                ["source"] = new string('\n', file.Value!["lines"]!.GetValue<int>()),
                ["mutants"] = new JsonArray([.. file.Value["mutants"]!.AsArray().Select(Mutant)]),
            }))),
            ["testFiles"] = new JsonObject(run["testFiles"]!.AsObject().Select(file => KeyValuePair.Create(file.Key, (JsonNode?)new JsonObject
            {
                ["tests"] = new JsonArray([.. file.Value!["tests"]!.AsArray().Select(Test)]),
            }))),
        };
        var measured = files.Where(file => file.Value!["changed"] is not null).ToList();

        var estimate = Estimates.Of(baseline, measured.Select(file => file.Key), Changed(measured), Changed(run["testFiles"]!.AsObject()))
            .Concat(Estimates.Added(baseline, run["added"]!.AsObject().ToDictionary(file => file.Key, file => file.Value!.GetValue<int>())))
            .Sum(file => file.Estimate);

        estimate.Should().BeInRange((int)(retested * (1 - Tolerance)), (int)(retested * (1 + Tolerance)));
    }

    private static JsonNode Mutant(JsonNode? row)
    {
        var fields = row!.AsArray();
        return new JsonObject
        {
            ["status"] = fields.Count > 3 ? fields[3]!.GetValue<string>() : "Killed",
            ["location"] = new JsonObject
            {
                ["start"] = new JsonObject { ["line"] = fields[0]!.GetValue<int>() },
                ["end"] = new JsonObject { ["line"] = fields[1]!.GetValue<int>() },
            },
            ["killedBy"] = fields[2]!.DeepClone(),
            ["coveredBy"] = fields.Count > 4 ? fields[4]!.DeepClone() : new JsonArray(),
        };
    }

    private static JsonNode Test(JsonNode? row)
    {
        var test = new JsonObject { ["id"] = row![0]!.GetValue<string>() };
        if (row[1] is { } line)
            test["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = line.GetValue<int>() } };
        return test;
    }

    private static Dictionary<string, IReadOnlyList<LineRange>> Changed(IEnumerable<KeyValuePair<string, JsonNode?>> files)
        => files.ToDictionary(
            file => file.Key,
            file => (IReadOnlyList<LineRange>)[.. (file.Value!["changed"] as JsonArray ?? []).Select(range => new LineRange(range![0]!.GetValue<int>(), range[1]!.GetValue<int>()))]);
}
