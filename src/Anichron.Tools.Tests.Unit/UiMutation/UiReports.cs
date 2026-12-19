using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>StrykerJS reports for the tests, whose mutants carry a location and maybe a status reason.</summary>
internal static class UiReports
{
    /// <summary>A mutant of <paramref name="file"/> on line <paramref name="line"/>, columns 3 to 9.</summary>
    /// <param name="file">The file.</param>
    /// <param name="status">Its status.</param>
    /// <param name="line">Its line.</param>
    /// <param name="reason">Its status reason, or <c>null</c> for none.</param>
    public static (string File, JsonObject Mutant) Mutant(string file, string status, int line, string? reason = null)
    {
        var mutant = new JsonObject
        {
            ["id"] = $"{line}",
            ["mutatorName"] = "BooleanLiteral",
            ["status"] = status,
            ["location"] = new JsonObject
            {
                ["start"] = new JsonObject { ["line"] = line, ["column"] = 3 },
                ["end"] = new JsonObject { ["line"] = line, ["column"] = 9 },
            },
        };
        if (reason is not null)
            mutant["statusReason"] = reason;
        return (file, mutant);
    }

    /// <summary>A report of <paramref name="mutants"/>, run under <paramref name="mutate"/>.</summary>
    /// <param name="mutate">The run's mutate list.</param>
    /// <param name="mutants">Each mutant, with its file.</param>
    public static JsonObject Of(string mutate, params (string File, JsonObject Mutant)[] mutants)
    {
        var files = new JsonObject();
        foreach (var group in mutants.GroupBy(mutant => mutant.File))
            files[group.Key] = new JsonObject { ["language"] = "typescript", ["mutants"] = new JsonArray([.. group.Select(mutant => mutant.Mutant.DeepClone())]) };
        return new JsonObject
        {
            ["schemaVersion"] = "2",
            ["thresholds"] = new JsonObject { ["high"] = 100, ["low"] = 100, ["break"] = 100 },
            ["config"] = new JsonObject { ["mutate"] = new JsonArray(mutate) },
            ["files"] = files,
        };
    }
}
