using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>The kinds of answer a result holds, in the order a run's end counts them.</summary>
internal static class AnswerKinds
{
    public const string Ok = "ok";
    public const string Issue = "issue";
    public const string Note = "note";
    public const string Skip = "skip";

    public static IReadOnlyList<string> All => [Ok, Issue, Note, Skip];
}

/// <summary>What the maintainer answered.</summary>
/// <param name="Kind">One of <see cref="AnswerKinds"/>.</param>
internal sealed record Answer(string Kind)
{
    /// <summary>The reason of each check of a leg that was skipped whole.</summary>
    public const string AreaSkipped = "area skipped";

    /// <summary>The reason of each check of a condition's pass that was skipped whole.</summary>
    public const string PassSkipped = "pass skipped";

    public string? Seen { get; init; }

    public string? Expected { get; init; }

    public string? Note { get; init; }

    public string? Reason { get; init; }
}

/// <summary>What an answer to a shown check leaves beside the report.</summary>
/// <param name="ShownAt">When the check was shown.</param>
/// <param name="Log">Its log, relative to the report's folder.</param>
/// <param name="Images">Its images, relative to the report's folder.</param>
internal sealed record Evidence(string ShownAt, string? Log, IReadOnlyList<string> Images);

/// <summary>One result of a report, over its JSON (its fields: <c>tools/hands-on/README.md</c>).</summary>
/// <param name="Json">The result as the report holds it.</param>
internal sealed record Result(JsonObject Json)
{
    public string Id => (string)Json["id"]!;

    public string? Area => (string?)Json["area"];

    public string? Do => (string?)Json["do"];

    public string? See => (string?)Json["see"];

    /// <summary>The id of the condition it was answered under; <c>null</c> without one.</summary>
    public string? Needs => (string?)Json["needs"];

    public string? Answer => (string?)Json["answer"];

    public string? Seen => (string?)Json["seen"];

    public string? Expected => (string?)Json["expected"];

    public string? Note => (string?)Json["note"];

    public string? Reason => (string?)Json["reason"];

    public string? Log => (string?)Json["log"];

    public IEnumerable<string> Images => (Json["images"]?.AsArray() ?? []).Select(image => (string)image!);

    public string? AnsweredAt => (string?)Json["answeredAt"];

    /// <summary>The issue <c>/hands-on-report</c> made of the finding, or joined it to; <c>null</c> without one.</summary>
    public int? Issue => (int?)Json["issue"];

    /// <summary>Why nothing is to be done about the finding; <c>null</c> when that was not decided.</summary>
    public string? Dropped => (string?)Json["dropped"];

    /// <summary>When the finding this result verifies was answered; <c>null</c> on a run's own result.</summary>
    public string? Verifies => (string?)Json["verifies"];

    public bool IsFinding => Answer is AnswerKinds.Issue or AnswerKinds.Note;

    public bool IsBlockingIssue => Answer == AnswerKinds.Issue && (bool)Json["blocking"]!;

    /// <summary>A report's order: the blocking issues, the other issues, the rest.</summary>
    public int Order => Answer switch
    {
        AnswerKinds.Issue when IsBlockingIssue => 0,
        AnswerKinds.Issue => 1,
        _ => 2,
    };

    /// <summary>The result of <paramref name="answer"/> to <paramref name="check"/>.</summary>
    /// <param name="areaId">The check's area.</param>
    /// <param name="check">The check.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="evidence">What it leaves; <c>null</c> when the check was never shown.</param>
    /// <param name="status">The testbed's status then; <c>null</c> when it could not be read.</param>
    /// <param name="at">When it was answered.</param>
    public static Result Of(string areaId, Check check, Answer answer, Evidence? evidence, JsonObject? status, string at)
    {
        var json = new JsonObject
        {
            ["id"] = check.Id,
            ["area"] = areaId,
            ["do"] = check.Do,
            ["see"] = check.See,
            ["blocking"] = check.Blocking,
            ["refs"] = RunReport.Listed(check.Refs),
            ["answer"] = answer.Kind,
        };
        (string Name, string? Value)[] optional =
        [
            ("needs", check.Needs),
            ("seen", answer.Seen), ("expected", answer.Expected), ("note", answer.Note), ("reason", answer.Reason),
            ("shownAt", evidence?.ShownAt), ("log", evidence?.Log),
        ];
        foreach (var (name, value) in optional.Where(field => field.Value is not null))
            json[name] = value;
        if (evidence is { Images: { Count: > 0 } images })
            json["images"] = RunReport.Listed(images);
        json["knobs"] = status?["knobs"]?.DeepClone();
        json["build"] = status?["build"]?.DeepClone();
        json["answeredAt"] = at;
        return new Result(json);
    }
}

/// <summary>What a new report says of its run.</summary>
/// <param name="Device">The device.</param>
/// <param name="Scope">The scope's name.</param>
/// <param name="Areas">The ids of the picked areas; <c>null</c> for every area.</param>
/// <param name="Checks">The ids of the checks it was started for; <c>null</c> when none were named.</param>
/// <param name="Os">The device's OS and version.</param>
/// <param name="Browser">Its browser and version.</param>
/// <param name="Build">The testbed's build.</param>
internal sealed record RunDetails(Device Device, string Scope, IEnumerable<string>? Areas, IEnumerable<string>? Checks, string Os, string Browser, JsonNode? Build);

/// <summary>
/// A run's report, over its JSON (its fields: <c>tools/hands-on/README.md</c>). Every change is written at once, and a
/// field it does not know is written back as it was read.
/// </summary>
/// <param name="path">The report's file.</param>
/// <param name="document">What the file holds.</param>
internal sealed class RunReport(string path, JsonObject document)
{
    private static JsonSerializerOptions Format => new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Path => path;

    public string Folder => System.IO.Path.GetDirectoryName(path)!;

    /// <summary>The report's name, and its attachments' folder beside it.</summary>
    public string Stem => System.IO.Path.GetFileNameWithoutExtension(path);

    public string? Scope => (string?)document["scope"];

    /// <summary>The ids of the picked areas; <c>null</c> when the run covers every area.</summary>
    public IEnumerable<string>? Areas => document["areas"]?.AsArray().Select(area => (string)area!);

    /// <summary>The ids of the checks the run was started for; <c>null</c> when none were named.</summary>
    public IEnumerable<string>? Checks => document["checks"]?.AsArray().Select(check => (string)check!);

    /// <summary>The file name of the report whose findings this one asks again; <c>null</c> for a run's own report.</summary>
    public string? Verifies => (string?)document["verifies"];

    public string? Started => (string?)document["started"];

    public JsonNode? Build => document["build"];

    public bool IsFinished => document["finished"] is not null;

    public IEnumerable<Result> Results => ResultArray.Select(result => new Result(result!.AsObject()));

    public IReadOnlySet<string> AnsweredIds => Results.Select(result => result.Id).ToHashSet();

    /// <summary>How often each kind was answered, as a run's end says it.</summary>
    public string Counts => string.Join(", ", AnswerKinds.All.Select(kind => $"{Results.Count(result => result.Answer == kind)} {kind}"));

    private JsonArray ResultArray => document["results"]!.AsArray();

    /// <summary>The time as a report writes it.</summary>
    /// <param name="clock">The clock.</param>
    public static string Now(TimeProvider clock) => clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static JsonArray Listed(IEnumerable<string> words) => [.. words.Select(word => JsonValue.Create(word))];

    public static RunReport Load(string path) => new(path, JsonNode.Parse(File.ReadAllText(path))!.AsObject());

    /// <summary>The report the maintainer or a skill named.</summary>
    /// <param name="path">Its file.</param>
    /// <exception cref="ToolStopException">There is no report.</exception>
    public static RunReport LoadNamed(string path)
        => Parsed(path) is { } document && document["results"] is JsonArray
            ? new RunReport(path, document)
            : throw new ToolStopException($"{path} is not a report");

    private static JsonObject? Parsed(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="areaId"/>'s "Anything else?" ended, or its first leg was skipped.</summary>
    /// <param name="areaId">The area.</param>
    public bool IsAreaDone(string areaId) => document["areasDone"]?.AsArray().Any(area => (string?)area == areaId) == true;

    public void Add(params IReadOnlyList<Result> results)
    {
        foreach (var result in results)
            Insert(result);
        Save();
    }

    public void Remove(Result result)
    {
        ResultArray.Remove(result.Json);
        Save();
    }

    /// <summary>Records what became of a finding, in place of what was recorded before.</summary>
    /// <param name="id">Its result's id.</param>
    /// <param name="answeredAt">When it was answered.</param>
    /// <param name="issue">Its issue; <c>null</c> when it was dropped.</param>
    /// <param name="dropped">Why it was dropped; <c>null</c> when it has an issue.</param>
    /// <exception cref="ToolStopException">Not one result has that id and time.</exception>
    public void Record(string id, string answeredAt, int? issue, string? dropped)
    {
        var named = Results.Where(result => result.Id == id && result.AnsweredAt == answeredAt).ToList();
        if (named.Count != 1)
            throw new ToolStopException($"{path} has {(named.Count == 0 ? "no result" : $"{named.Count} results")} {id} answered at {answeredAt}");
        var json = named[0].Json;
        json.Remove("issue");
        json.Remove("dropped");
        if (issue is not null)
            json["issue"] = issue;
        else
            json["dropped"] = dropped;
        Save();
    }

    /// <summary>Marks an area done, with the results of the checks it leaves unasked.</summary>
    /// <param name="areaId">The area.</param>
    /// <param name="unasked">Their results.</param>
    public void EndArea(string areaId, params IReadOnlyList<Result> unasked)
    {
        (document["areasDone"] ??= new JsonArray()).AsArray().Add(areaId);
        Add(unasked);
    }

    public void Finish(string at)
    {
        document["finished"] = at;
        Save();
    }

    public void Abandon(string at)
    {
        document["abandoned"] = true;
        Finish(at);
    }

    public void Save()
    {
        File.WriteAllText($"{path}.part", document.ToJsonString(Format) + "\n");
        File.Move($"{path}.part", path, overwrite: true);
    }

    private void Insert(Result result) => ResultArray.Insert(Results.Count(other => other.Order <= result.Order), result.Json);
}

/// <summary>The reports, a folder per device.</summary>
/// <param name="root">Where the devices' folders lie.</param>
internal sealed class ReportFolder(string root)
{
    /// <summary>A device's reports, oldest first.</summary>
    /// <param name="deviceId">The device.</param>
    public IReadOnlyList<RunReport> Of(string deviceId)
    {
        var folder = Path.Combine(root, deviceId);
        return Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal).Select(RunReport.Load)]
            : [];
    }

    /// <summary>Writes the report of a run that starts now, named for its start.</summary>
    /// <param name="run">What it says of its run.</param>
    /// <param name="started">When the run started.</param>
    public RunReport Start(RunDetails run, string started)
    {
        var folder = Path.Combine(root, run.Device.Id);
        Directory.CreateDirectory(folder);
        var document = new JsonObject
        {
            ["device"] = run.Device.Id,
            ["deviceName"] = run.Device.Name,
            ["scope"] = run.Scope,
            ["os"] = run.Os,
            ["browser"] = run.Browser,
            ["build"] = run.Build?.DeepClone(),
            ["started"] = started,
            ["finished"] = null,
            ["results"] = new JsonArray(),
        };
        if (run.Areas is not null)
            document["areas"] = RunReport.Listed(run.Areas);
        if (run.Checks is not null)
            document["checks"] = RunReport.Listed(run.Checks);
        var name = started.Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        var report = new RunReport(Path.Combine(folder, $"{name}.json"), document);
        report.Save();
        return report;
    }
}
