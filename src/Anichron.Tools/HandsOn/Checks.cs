using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>What <c>tools/hands-on/checks.json</c> holds (tools/hands-on/README.md).</summary>
/// <param name="Devices">The devices, in the file's order.</param>
/// <param name="Areas">The areas, in the file's order.</param>
internal sealed record Checklist(IReadOnlyList<Device> Devices, IReadOnlyList<Area> Areas);

internal sealed record Device(string Id, string Name);

internal sealed record Area(string Id, string Name, string Summary, string StartIn, string TapAround)
{
    public IReadOnlyList<Check> Checks { get; init; } = [];

    public IReadOnlyList<IReadOnlyList<string>> Setup { get; init; } = [];

    public IReadOnlyList<IReadOnlyList<string>> Reset { get; init; } = [];
}

internal sealed record Check(string Id, string Text, bool Blocking)
{
    public IReadOnlyList<string> Devices { get; init; } = [];

    public IReadOnlyList<string> Refs { get; init; } = [];

    public IReadOnlyList<string>? Command { get; init; }

    /// <summary>The ids of the testbed cases its text names.</summary>
    public IReadOnlyList<string> Cases { get; init; } = [];

    /// <summary>The seconds its timer counts down; 0 without one.</summary>
    public int Wait { get; init; }

    /// <summary>It names why it can't be made fast, and is never asked.</summary>
    public bool NotCovered { get; init; }
}

/// <summary>Reads <c>tools/hands-on/checks.json</c> and holds its rules (tools/hands-on/README.md).</summary>
internal static partial class Checks
{
    private const string anythingElse = ".anything-else";

    private static (string Name, string Type)[] AreaFields
        => [("id", "string"), ("name", "string"), ("summary", "string"), ("startIn", "string"), ("tapAround", "string"), ("checks", "array")];

    private static (string Name, string Type)[] CheckFields
        => [("id", "string"), ("text", "string"), ("devices", "array"), ("blocking", "boolean"), ("refs", "array")];

    /// <summary>What an area ends with, recorded as if it were a check.</summary>
    /// <param name="areaId">The area.</param>
    public static Check AnythingElse(string areaId) => new(areaId + anythingElse, "Anything else?", Blocking: false);

    /// <summary>Reads the checks file, once it breaks no rule.</summary>
    /// <param name="path">The file.</param>
    /// <param name="testbed">Lists the commands and cases a check may name.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It could not be read, or names each rule it breaks.</exception>
    public static async Task<Checklist> ReadAsync(string path, ITestbed testbed, CancellationToken ct)
    {
        JsonNode? checks;
        try
        {
            checks = JsonNode.Parse(await File.ReadAllTextAsync(path, ct));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new ToolStopException($"{path} is not valid JSON");
        }

        var commands = await testbed.CommandsAsync(ct)
            ?? throw new ToolStopException($"cannot read the commands' arguments from {testbed.Path}");
        var cases = await testbed.CasesAsync(ct)
            ?? throw new ToolStopException($"cannot read the cases' ids from {testbed.Path}");
        var errors = Validate(checks, commands, cases);
        return errors.Count > 0
            ? throw new ToolStopException(string.Join('\n', errors))
            : new Checklist(
                [.. checks!["devices"]!.AsObject().Select(device => new Device(device.Key, (string)device.Value!))],
                [.. checks["areas"]!.AsArray().Select(area => AreaOf(area!))]);
    }

    private static Area AreaOf(JsonNode area)
        => new((string)area["id"]!, (string)area["name"]!, (string)area["summary"]!, (string)area["startIn"]!, (string)area["tapAround"]!)
        {
            Checks = [.. area["checks"]!.AsArray().Select(check => CheckOf(check!.AsObject()))],
            Setup = [.. Items(area["setup"]).Select(Words)],
            Reset = [.. Items(area["reset"]).Select(Words)],
        };

    private static Check CheckOf(JsonObject check) => new((string)check["id"]!, (string)check["text"]!, (bool)check["blocking"]!)
    {
        Devices = Words(check["devices"]),
        Refs = Words(check["refs"]),
        Command = check["command"] is { } command ? Words(command) : null,
        Cases = [.. CasesIn(check["text"]).Distinct()],
        Wait = (int?)check["wait"] ?? 0,
        NotCovered = check.ContainsKey("notCovered"),
    };

    private static IReadOnlyList<string> Words(JsonNode? list) => [.. Items(list).Select(word => (string)word!)];

    /// <summary>Every rule the checks break, one line each.</summary>
    /// <param name="checks">The parsed file.</param>
    /// <param name="commands">The testbed commands a check may run, each with its number of arguments.</param>
    /// <param name="cases">The ids of the checklist's cases, which a check's text names in backticks.</param>
    public static IReadOnlyList<string> Validate(JsonNode? checks, JsonObject commands, JsonArray cases)
    {
        var errors = new List<string>();
        var devices = checks?["devices"] as JsonObject;
        if (devices is not { Count: > 0 } || devices.Any(device => device.Value?.GetValueKind() != JsonValueKind.String))
            errors.Add("devices: an object of device id to name");
        if (checks?["areas"] is not JsonArray)
            errors.Add("areas: a list");
        var areas = Items(checks?["areas"]);
        var ids = cases.Select(Text).ToHashSet();
        foreach (var area in areas)
        {
            var where = $"area {Text(area?["id"]) ?? "?"}";
            errors.AddRange(Missing(where, area, AreaFields));
            foreach (var list in new[] { area?["setup"], area?["reset"] })
            {
                if (list is null or JsonArray)
                    errors.AddRange(Items(list).Select(command => CommandError(where, command, commands)).OfType<string>());
                else
                    errors.Add($"{where}: setup and reset are lists of commands");
            }

            foreach (var check in Items(area?["checks"]))
                errors.AddRange(CheckErrors(check, devices, commands, ids));
        }

        errors.AddRange(Duplicates("area", areas.Select(area => area?["id"])));
        errors.AddRange(Duplicates("check", areas.SelectMany(area => Items(area?["checks"])).Select(check => check?["id"])));
        return errors;
    }

    private static IEnumerable<string> CheckErrors(JsonNode? check, JsonObject? devices, JsonObject commands, HashSet<string?> cases)
    {
        var where = $"check {Text(check?["id"]) ?? "?"}";
        foreach (var error in Missing(where, check, CheckFields))
            yield return error;
        foreach (var device in Items(check?["devices"]))
        {
            if (device?.GetValueKind() != JsonValueKind.String || devices?.ContainsKey(device.GetValue<string>()) != true)
                yield return $"{where}: unknown device {Text(device)}";
        }

        foreach (var reference in Items(check?["refs"]).Where(reference => reference?.GetValueKind() != JsonValueKind.String))
            yield return $"{where}: ref {Text(reference) ?? "null"} is not a string";
        foreach (var name in CasesIn(check?["text"]).Where(name => !cases.Contains(name)))
            yield return $"{where}: unknown case {name}";
        if (check?["command"] is { } command && CommandError(where, command, commands) is { } commandError)
            yield return commandError;
        if (check is JsonObject fields && fields.TryGetPropertyValue("wait", out var wait) && !IsWholeSeconds(wait))
            yield return $"{where}: wait is not a positive whole number of seconds";
        if (check?["id"] is JsonValue id && id.GetValueKind() == JsonValueKind.String && ((string)id!).EndsWith(anythingElse, StringComparison.Ordinal))
            yield return $"{where}: ids ending in {anythingElse} are reserved for anything-else entries";
    }

    private static IEnumerable<string> CasesIn(JsonNode? text) => Backticked().Matches($"{Text(text)}").Select(match => match.Groups[1].Value);

    [GeneratedRegex("`([^`]*)`")]
    private static partial Regex Backticked();

    private static bool IsWholeSeconds(JsonNode? wait)
        => wait?.GetValueKind() == JsonValueKind.Number && wait.AsValue().TryGetValue<int>(out var seconds) && seconds > 0;

    private static string? CommandError(string where, JsonNode? command, JsonObject commands)
    {
        var valid = command is JsonArray { Count: > 0 } words
            && words.All(word => word?.GetValueKind() == JsonValueKind.String)
            && commands[(string)words[0]!] is JsonValue arity
            && (int)arity == words.Count - 1;
        return valid
            ? null
            : $"{where}: {command?.ToJsonString() ?? "null"} is not a command a check may run ({string.Join(", ", commands.Select(c => c.Key))})";
    }

    private static IEnumerable<string> Missing(string where, JsonNode? item, (string Name, string Type)[] fields)
        => fields
            .Where(field => item is not JsonObject found || !found.TryGetPropertyValue(field.Name, out var value) || Type(value) != field.Type)
            .Select(field => $"{where}: {field.Name} is missing or not a {field.Type}");

    private static IEnumerable<string> Duplicates(string kind, IEnumerable<JsonNode?> ids)
        => ids.Select(Text).GroupBy(id => id ?? "null").Where(group => group.Count() > 1)
            .Select(group => group.Key).Order(StringComparer.Ordinal)
            .Select(id => $"duplicate {kind} id {id}");

    private static List<JsonNode?> Items(JsonNode? list) => list is JsonArray items ? [.. items] : [];

    private static string? Text(JsonNode? value) => value switch
    {
        null => null,
        JsonValue text when text.GetValueKind() == JsonValueKind.String => (string)text!,
        _ => value.ToJsonString(),
    };

    private static string? Type(JsonNode? value) => value?.GetValueKind() switch
    {
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        _ => null,
    };
}
