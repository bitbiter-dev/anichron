using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>The rules of <c>tools/hands-on/checks.json</c> (tools/hands-on/README.md).</summary>
internal static partial class Checks
{
    private static (string Name, string Type)[] AreaFields
        => [("id", "string"), ("name", "string"), ("summary", "string"), ("startIn", "string"), ("tapAround", "string"), ("checks", "array")];

    private static (string Name, string Type)[] CheckFields
        => [("id", "string"), ("text", "string"), ("devices", "array"), ("blocking", "boolean"), ("refs", "array")];

    /// <summary>Every rule the checks break, one line each.</summary>
    /// <param name="checks">The parsed file.</param>
    /// <param name="commands">The testbed commands a check may run, each with its number of arguments.</param>
    /// <param name="cases">The ids of the checklist's cases, which a check's text names in backticks.</param>
    public static IReadOnlyList<string> Validate(JsonNode? checks, JsonObject commands, JsonArray cases)
    {
        var errors = new List<string>();
        var devices = checks?["devices"] as JsonObject;
        if (devices is not { Count: > 0 })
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

        foreach (var name in Backticked().Matches(Text(check?["text"]) ?? "").Select(match => match.Groups[1].Value).Where(name => !cases.Contains(name)))
            yield return $"{where}: unknown case {name}";
        if (check?["command"] is { } command && CommandError(where, command, commands) is { } commandError)
            yield return commandError;
        if (check is JsonObject fields && fields.TryGetPropertyValue("wait", out var wait) && !IsWholeSeconds(wait))
            yield return $"{where}: wait is not a positive whole number of seconds";
        if (check?["id"] is JsonValue id && id.GetValueKind() == JsonValueKind.String && ((string)id!).EndsWith(".anything-else", StringComparison.Ordinal))
            yield return $"{where}: ids ending in .anything-else are reserved for anything-else entries";
    }

    [GeneratedRegex("`([^`]*)`")]
    private static partial Regex Backticked();

    private static bool IsWholeSeconds(JsonNode? wait)
        => wait?.GetValueKind() == JsonValueKind.Number && (decimal)wait is var seconds && seconds == decimal.Floor(seconds) && seconds > 0;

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
