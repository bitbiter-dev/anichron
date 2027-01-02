using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>Reads the index and the area files of <c>tools/hands-on/</c> and holds their rules (tools/hands-on/README.md).</summary>
internal static partial class Checks
{
    private const string anythingElse = ".anything-else";

    private const int doWords = 30;

    private const int seeWords = 25;

    private const string stringType = "a string";

    private const string arrayType = "an array";

    private const string booleanType = "a boolean";

    private static (string Name, string Type)[] ConditionFields => [("id", stringType), ("name", stringType), ("set", stringType), ("unset", stringType)];

    private static (string Name, string Type)[] AreaFields
        => [("id", stringType), ("name", stringType), ("summary", stringType), ("startIn", stringType), ("tapAround", stringType), ("steps", arrayType)];

    private static (string Name, string Type)[] StepFields => [("do", stringType), ("checks", arrayType)];

    private static (string Name, string Type)[] CheckFields => [("id", stringType), ("see", stringType)];

    private static (string Name, string Type)[] SharedFields => [("devices", arrayType), ("refs", arrayType), ("blocking", booleanType)];

    private static string[] IndexNames() => ["devices", "groups", "conditions", "areas"];

    private static string[] ConditionNames() => Names(ConditionFields);

    private static string[] AreaNames() => [.. Names(AreaFields), .. Names(SharedFields), "setup", "reset"];

    private static string[] StepNames() => [.. Names(StepFields), .. Names(SharedFields), "setup", "command", "wait"];

    private static string[] CheckNames() => [.. Names(CheckFields), .. Names(SharedFields), "needs", "notCovered"];

    private static string[] Names((string Name, string Type)[] fields) => [.. fields.Select(field => field.Name)];

    /// <summary>What an area ends with, recorded as if it were a check.</summary>
    /// <param name="area">The area.</param>
    public static Check AnythingElse(Area area) => new(area.Id + anythingElse, area.TapAround, "Anything else?", Blocking: false);

    public static bool IsAnythingElse(string id) => id.EndsWith(anythingElse, StringComparison.Ordinal);

    /// <summary>Reads the index and the area files beside it, once they break no rule.</summary>
    /// <param name="path">The index.</param>
    /// <param name="testbed">Lists the commands and cases a step and its checks may name.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A file could not be read, or names each rule they break.</exception>
    public static async Task<Checklist> ReadAsync(string path, ITestbed testbed, CancellationToken ct)
    {
        var index = await ParseAsync(path, ct);
        var folder = Path.Combine(Path.GetDirectoryName(path)!, "areas");
        var areas = new Dictionary<string, JsonNode?>();
        foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
            areas[Path.GetFileNameWithoutExtension(file)] = await ParseAsync(file, ct);

        var commands = await testbed.CommandsAsync(ct)
            ?? throw new ToolStopException($"cannot read the commands' arguments from {testbed.Path}");
        var cases = await testbed.CasesAsync(ct)
            ?? throw new ToolStopException($"cannot read the cases' ids from {testbed.Path}");
        return Valid(index, areas, commands, cases);
    }

    /// <summary>Reads the checks of a commit, once they break no rule but the testbed's, which that commit's CI held them to.</summary>
    /// <param name="files">The commit's files.</param>
    /// <exception cref="ToolStopException">A file could not be read, or names each rule they break.</exception>
    public static Checklist Read(CommittedChecks files)
        => Valid(Parse("checks.json", files.Index), files.Areas.ToDictionary(area => area.Key, area => Parse($"areas/{area.Key}.json", area.Value)), null, null);

    private static Checklist Valid(JsonNode? index, Dictionary<string, JsonNode?> areas, JsonObject? commands, JsonArray? cases)
    {
        var errors = Validate(index, areas, commands, cases);
        return errors.Count > 0
            ? throw new ToolStopException(string.Join('\n', errors))
            : ChecklistOf(index!, areas);
    }

    private static async Task<JsonNode?> ParseAsync(string path, CancellationToken ct)
    {
        try
        {
            return Parse(path, await File.ReadAllTextAsync(path, ct));
        }
        catch (IOException e)
        {
            throw Unreadable(path, e);
        }
    }

    private static JsonNode? Parse(string path, string text)
    {
        try
        {
            return JsonNode.Parse(text, documentOptions: new() { AllowDuplicateProperties = false });
        }
        catch (JsonException e)
        {
            throw Unreadable(path, e);
        }
    }

    private static ToolStopException Unreadable(string path, Exception e) => new($"{path} cannot be read: {e.Message}");

    private static Checklist ChecklistOf(JsonNode index, Dictionary<string, JsonNode?> areas)
    {
        var names = DeviceNames(index);
        return new Checklist(
            [.. index["devices"]!.AsObject().Select(device => new Device(device.Key, (string)device.Value!))],
            [.. Items(index["conditions"]).Select(c => new Condition((string)c!["id"]!, (string)c["name"]!, (string)c["set"]!, (string)c["unset"]!))],
            [.. Words(index["areas"]).Select(id => AreaOf(areas[id]!, names))]);
    }

    private static Area AreaOf(JsonNode area, Dictionary<string, IReadOnlyList<string>> names)
        => new((string)area["id"]!, (string)area["name"]!, (string)area["summary"]!, (string)area["startIn"]!, (string)area["tapAround"]!)
        {
            Steps = [.. Items(area["steps"]).Select(step => StepOf(step!, Shared.None.Under(area), names))],
            Setup = Commands(area["setup"]),
            Reset = Commands(area["reset"]),
        };

    private static Step StepOf(JsonNode step, Shared inherited, Dictionary<string, IReadOnlyList<string>> names)
        => new((string)step["do"]!)
        {
            Checks = [.. Items(step["checks"]).Select(check => CheckOf(check!.AsObject(), step["do"]!, inherited.Under(step), names))],
            Setup = Commands(step["setup"]),
            Command = step["command"] is { } command ? Words(command) : null,
            Wait = (int?)step["wait"] ?? 0,
        };

    private static Check CheckOf(JsonObject check, JsonNode action, Shared inherited, Dictionary<string, IReadOnlyList<string>> names)
    {
        var shared = inherited.Under(check);
        return new((string)check["id"]!, action.GetValue<string>(), (string)check["see"]!, (bool)shared.Blocking!)
        {
            Devices = Expanded(shared.Devices, names),
            Refs = Words(shared.Refs),
            Needs = (string?)check["needs"],
            Cases = [.. CasesIn(action).Concat(CasesIn(check["see"])).Distinct()],
            NotCovered = check.ContainsKey("notCovered"),
        };
    }

    private static IReadOnlyList<IReadOnlyList<string>> Commands(JsonNode? commands) => [.. Items(commands).Select(Words)];

    private static IReadOnlyList<string> Words(JsonNode? words) => [.. Items(words).Select(word => (string)word!)];

    /// <summary>Every rule the files break, one line each.</summary>
    /// <param name="index">The parsed index.</param>
    /// <param name="areas">The parsed area files, by their name without its extension.</param>
    /// <param name="commands">The testbed commands a step may run, each with its number of arguments; <c>null</c> to take any.</param>
    /// <param name="cases">The ids of the checklist's cases, which a text names in backticks; <c>null</c> to take any.</param>
    public static IReadOnlyList<string> Validate(
        JsonNode? index, IReadOnlyDictionary<string, JsonNode?> areas, JsonObject? commands, JsonArray? cases)
    {
        var errors = IndexErrors(index).ToList();
        var listed = Items(Field(index, "areas")).Select(Text).OfType<string>().ToList();
        errors.AddRange(listed.Except(areas.Keys).Select(id => $"area {id}: areas/{id}.json is missing"));
        errors.AddRange(areas.Keys.Except(listed).Select(id => $"area {id}: the index doesn't list areas/{id}.json"));
        var known = new Known(
            DeviceNames(index),
            [.. Items(Field(index, "conditions")).Select(condition => (Text(Field(condition, "id")), Text(Field(condition, "name"))))],
            commands,
            cases?.Select(Text).ToHashSet());
        var files = listed.Distinct().Where(areas.ContainsKey).Select(id => (Id: id, Area: areas[id])).ToList();
        errors.AddRange(files.SelectMany(file => AreaErrors(file.Id, file.Area, known)));
        errors.AddRange(Duplicates("area", listed));
        errors.AddRange(Duplicates(
            "check",
            files.SelectMany(file => Items(Field(file.Area, "steps"))).SelectMany(step => Items(Field(step, "checks"))).Select(check => Text(Field(check, "id")))));
        return errors;
    }

    private static IEnumerable<string> IndexErrors(JsonNode? index)
    {
        foreach (var error in Unlisted("index", index, IndexNames()))
            yield return error;
        var devices = Field(index, "devices") as JsonObject;
        if (devices is not { Count: > 0 } || devices.Any(device => Type(device.Value) != stringType))
            yield return "devices: an object of device id to name";
        foreach (var (name, members) in Field(index, "groups") as JsonObject ?? [])
        {
            if (devices?.ContainsKey(name) == true)
                yield return $"group {name}: a device has that id";
            if (members is not JsonArray { Count: > 0 })
                yield return $"group {name}: a list of at least one device";
            foreach (var member in UnknownDevices(members, id => devices?.ContainsKey(id) == true))
                yield return $"group {name}: unknown device {member}";
        }

        if (Field(index, "conditions") is not JsonArray)
            yield return "conditions: a list";
        foreach (var condition in Items(Field(index, "conditions")))
        {
            var where = $"condition {Text(Field(condition, "id")) ?? "?"}";
            foreach (var error in Missing(where, condition, ConditionFields).Concat(Unlisted(where, condition, ConditionNames())))
                yield return error;
        }

        foreach (var error in Duplicates("condition", Items(Field(index, "conditions")).Select(condition => Text(Field(condition, "id")))))
            yield return error;
        if (Field(index, "areas") is not JsonArray areas || areas.Any(area => Type(area) != stringType))
            yield return "areas: a list of area ids";
    }

    private static IEnumerable<string> AreaErrors(string id, JsonNode? area, Known known)
    {
        var where = $"area {id}";
        var shared = Shared.None.Under(area);
        var fileId = Text(Field(area, "id"));
        return
        [
            .. Missing(where, area, AreaFields),
            .. Unlisted(where, area, AreaNames()),
            .. Empty(where, area, "steps"),
            .. fileId is null || fileId == id ? Enumerable.Empty<string>() : [$"{where}: its file's id is {fileId}"],
            .. SharedErrors(where, area, Shared.None, known),
            .. CommandListErrors(where, "setup", area, known),
            .. CommandListErrors(where, "reset", area, known),
            .. Items(Field(area, "steps")).SelectMany((step, i) => StepErrors($"{where}, step {i + 1}", step, shared, known)),
        ];
    }

    private static IEnumerable<string> StepErrors(string where, JsonNode? step, Shared inherited, Known known)
    {
        var shared = inherited.Under(step);
        return
        [
            .. Missing(where, step, StepFields),
            .. Unlisted(where, step, StepNames()),
            .. Empty(where, step, "checks"),
            .. FormErrors(where, "do", step, doWords, known),
            .. SharedErrors(where, step, inherited, known),
            .. CommandListErrors(where, "setup", step, known),
            .. Field(step, "command") is { } command ? CommandErrors(where, command, known) : [],
            .. step is JsonObject fields && fields.TryGetPropertyValue("wait", out var wait) && !IsWholeSeconds(wait)
                ? [$"{where}: wait is not a positive whole number of seconds"]
                : Enumerable.Empty<string>(),
            .. Items(Field(step, "checks")).SelectMany(check => CheckErrors(check, shared, known)),
        ];
    }

    private static IEnumerable<string> CheckErrors(JsonNode? check, Shared inherited, Known known)
    {
        var id = Text(Field(check, "id"));
        var where = $"check {id ?? "?"}";
        string[] errors =
        [
            .. Missing(where, check, CheckFields),
            .. Unlisted(where, check, CheckNames()),
            .. FormErrors(where, "see", check, seeWords, known),
            .. SharedErrors(where, check, inherited, known),
            .. ReasonErrors(where, check),
        ];
        foreach (var error in errors)
            yield return error;
        var shared = inherited.Under(check);
        if (shared.Devices is null or JsonArray { Count: 0 })
            yield return $"{where}: no devices on it, its step or its area";
        if (shared.Blocking is null)
            yield return $"{where}: no blocking on it, its step or its area";
        if (check is JsonObject fields && fields.TryGetPropertyValue("needs", out var needs) && (needs is null || known.Conditions.All(condition => condition.Id != Text(needs))))
            yield return $"{where}: unknown condition {Text(needs) ?? "null"}";
        if (id is not null && IsAnythingElse(id))
            yield return $"{where}: ids ending in {anythingElse} are reserved for anything-else entries";
    }

    private static IEnumerable<string> ReasonErrors(string where, JsonNode? check)
    {
        if (check is not JsonObject fields || !fields.TryGetPropertyValue("notCovered", out var reason))
            return [];
        return Type(reason) == stringType && !string.IsNullOrWhiteSpace((string)reason!) ? [] : [$"{where}: notCovered is not a reason"];
    }

    /// <summary>The breaks of the one form an action and an expectation have.</summary>
    /// <param name="where">What holds it.</param>
    /// <param name="field">Its field.</param>
    /// <param name="item">Its step or check.</param>
    /// <param name="cap">How many words it may have.</param>
    /// <param name="known">What it may name.</param>
    private static IEnumerable<string> FormErrors(string where, string field, JsonNode? item, int cap, Known known)
    {
        if (Type(Field(item, field)) != stringType)
            yield break;
        var sentence = (string)Field(item, field)!;
        if (!OneSentence().IsMatch(sentence) || SentenceBreak().IsMatch(sentence))
            yield return $"{where}: {field} is not one sentence, a capital or a backtick first, a full stop last and no colon inside";
        var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (words > cap)
            yield return $"{where}: {field} has {words} words, over {cap}";
        foreach (var (_, name) in known.Conditions.Where(condition => condition.Name is not null && sentence.Contains(condition.Name, StringComparison.OrdinalIgnoreCase)))
            yield return $"{where}: {field} names the condition {name}, which needs says";
        foreach (var name in CasesIn(Field(item, field)).Where(name => known.Cases?.Contains(name) == false))
            yield return $"{where}: unknown case {name}";
    }

    [GeneratedRegex(@"\A[\p{Lu}`].*\.\z")]
    private static partial Regex OneSentence();

    [GeneratedRegex(@": |[.!?][""”)]* ")]
    private static partial Regex SentenceBreak();

    private static IEnumerable<string> SharedErrors(string where, JsonNode? item, Shared inherited, Known known)
    {
        foreach (var (name, type) in SharedFields.Where(field => item is JsonObject fields && fields.TryGetPropertyValue(field.Name, out var value) && Type(value) != field.Type))
            yield return $"{where}: {name} is not {type}";
        var (devices, refs, blocking) = Shared.None.Under(item);
        foreach (var device in UnknownDevices(devices, known.Devices.ContainsKey))
            yield return $"{where}: unknown device {device}";
        foreach (var reference in Items(refs).Where(reference => Type(reference) != stringType))
            yield return $"{where}: ref {Text(reference) ?? "null"} is not a string";
        if (devices is JsonArray && inherited.Devices is not null && Expanded(devices, known.Devices).ToHashSet().SetEquals(Expanded(inherited.Devices, known.Devices)))
            yield return $"{where}: devices repeats what it inherits";
        if (refs is JsonArray && Items(refs).Select(Text).ToHashSet().SetEquals(Items(inherited.Refs).Select(Text)))
            yield return $"{where}: refs repeats what it inherits";
        if (blocking is not null && JsonNode.DeepEquals(blocking, inherited.Blocking))
            yield return $"{where}: blocking repeats what it inherits";
    }

    private static IEnumerable<string?> UnknownDevices(JsonNode? devices, Func<string, bool> isKnown)
        => Items(devices).Where(device => Type(device) != stringType || !isKnown((string)device!)).Select(Text);

    /// <summary>What each name a <c>devices</c> list may hold stands for: a device for itself, a group for its devices.</summary>
    /// <param name="index">The parsed index.</param>
    private static Dictionary<string, IReadOnlyList<string>> DeviceNames(JsonNode? index)
    {
        var names = (Field(index, "devices") as JsonObject ?? []).ToDictionary(device => device.Key, device => (IReadOnlyList<string>)[device.Key]);
        foreach (var (name, members) in Field(index, "groups") as JsonObject ?? [])
            names.TryAdd(name, [.. Items(members).Select(Text).OfType<string>()]);
        return names;
    }

    private static IReadOnlyList<string> Expanded(JsonNode? devices, Dictionary<string, IReadOnlyList<string>> names)
        => [.. Items(devices).Select(Text).OfType<string>().SelectMany(name => names.GetValueOrDefault(name) ?? []).Distinct()];

    private static IEnumerable<string> CasesIn(JsonNode? sentence) => Backticked().Matches($"{Text(sentence)}").Select(match => match.Groups[1].Value);

    [GeneratedRegex("`([^`]*)`")]
    private static partial Regex Backticked();

    private static bool IsWholeSeconds(JsonNode? wait)
        => wait?.GetValueKind() == JsonValueKind.Number && wait.AsValue().TryGetValue<int>(out var seconds) && seconds > 0;

    private static IEnumerable<string> CommandListErrors(string where, string field, JsonNode? item, Known known)
        => Field(item, field) switch
        {
            null => [],
            JsonArray commands => commands.SelectMany(command => CommandErrors(where, command, known)),
            _ => [$"{where}: {field} is a list of commands"],
        };

    private static IEnumerable<string> CommandErrors(string where, JsonNode? command, Known known)
    {
        var valid = command is JsonArray { Count: > 0 } words
            && words.All(word => Type(word) == stringType)
            && (known.Arities is null || (known.Arities[(string)words[0]!] is JsonValue arity && (int)arity == words.Count - 1));
        return valid
            ? []
            : [$"{where}: {command?.ToJsonString() ?? "null"} is not a command a step may run ({string.Join(", ", (known.Arities ?? []).Select(c => c.Key))})"];
    }

    private static IEnumerable<string> Missing(string where, JsonNode? item, (string Name, string Type)[] fields)
        => fields.Where(field => Type(Field(item, field.Name)) != field.Type).Select(field => $"{where}: {field.Name} is missing or not {field.Type}");

    private static IEnumerable<string> Unlisted(string where, JsonNode? item, string[] names)
        => (item as JsonObject ?? []).Select(field => field.Key).Except(names).Select(name => $"{where}: unknown field {name}");

    private static IEnumerable<string> Empty(string where, JsonNode? item, string field)
        => Field(item, field) is JsonArray { Count: 0 } ? [$"{where}: {field} is empty"] : [];

    private static IEnumerable<string> Duplicates(string kind, IEnumerable<string?> ids)
        => ids.GroupBy(id => id ?? "null").Where(group => group.Count() > 1)
            .Select(group => group.Key).Order(StringComparer.Ordinal)
            .Select(id => $"duplicate {kind} id {id}");

    private static JsonNode? Field(JsonNode? item, string name) => (item as JsonObject)?[name];

    private static List<JsonNode?> Items(JsonNode? items) => items is JsonArray array ? [.. array] : [];

    private static string? Text(JsonNode? value) => value switch
    {
        null => null,
        JsonValue word when word.GetValueKind() == JsonValueKind.String => (string)word!,
        _ => value.ToJsonString(),
    };

    private static string? Type(JsonNode? value) => value?.GetValueKind() switch
    {
        JsonValueKind.Array => arrayType,
        JsonValueKind.String => stringType,
        JsonValueKind.True or JsonValueKind.False => booleanType,
        _ => null,
    };

    /// <summary>What may stand on an area, a step or a check; the nearest wins.</summary>
    /// <param name="Devices">The device ids and group names.</param>
    /// <param name="Refs">The PRs or issues behind it.</param>
    /// <param name="Blocking">Whether it must pass before the beta.</param>
    private sealed record Shared(JsonNode? Devices, JsonNode? Refs, JsonNode? Blocking)
    {
        public static Shared None => new(null, null, null);

        public Shared Under(JsonNode? item) => new(Field(item, "devices") ?? Devices, Field(item, "refs") ?? Refs, Field(item, "blocking") ?? Blocking);
    }

    /// <summary>What the area files may name.</summary>
    /// <param name="Devices">What each device id and group name stands for.</param>
    /// <param name="Conditions">Each condition's id and name.</param>
    /// <param name="Arities">Each testbed command's number of arguments; <c>null</c> for any command.</param>
    /// <param name="Cases">The testbed cases' ids; <c>null</c> for any case.</param>
    private sealed record Known(
        Dictionary<string, IReadOnlyList<string>> Devices, IReadOnlyList<(string? Id, string? Name)> Conditions, JsonObject? Arities, HashSet<string?>? Cases);
}
