using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>The kinds of answer a result holds, in the order a run's end counts them.</summary>
internal static class AnswerKinds
{
    public const string Ok = "ok";
    public const string Finding = "finding";
    public const string Skip = "skip";

    /// <summary>What a kind is called in a report that asks findings again.</summary>
    /// <param name="kind">The kind.</param>
    public static string Verifying(string kind) => kind switch
    {
        Ok => "fixed",
        Finding => "still there",
        _ => kind,
    };

    public static IReadOnlyList<string> All => [Ok, Finding, Skip];
}

/// <summary>What the maintainer answered.</summary>
/// <param name="Kind">One of <see cref="AnswerKinds"/>.</param>
internal sealed record Answer(string Kind)
{
    /// <summary>The reason of each check of a leg that was skipped whole.</summary>
    public const string AreaSkipped = "area skipped";

    /// <summary>The reason of each check of a condition's pass that was skipped whole.</summary>
    public const string PassSkipped = "pass skipped";

    /// <summary>What is wrong; <c>null</c> on a finding that is the same as an earlier one.</summary>
    public string? Finding { get; init; }

    /// <summary>The number of the finding this one repeats.</summary>
    public int? SameAs { get; init; }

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

    /// <summary>What to do and what to see in one, on a result from before checks had steps.</summary>
    public string? Text => (string?)Json["text"];

    public bool IsBlocking => (bool?)Json["blocking"] == true;

    public IEnumerable<string> Refs => (Json["refs"]?.AsArray() ?? []).Select(reference => (string)reference!);

    /// <summary>The id of the condition it was answered under; <c>null</c> without one.</summary>
    public string? Needs => (string?)Json["needs"];

    public string? Answer => (string?)Json["answer"];

    /// <summary>What is wrong, in a line; <c>null</c> on a finding that points to another.</summary>
    public string? Finding => (string?)Json["finding"];

    /// <summary>The finding's number in its report; <c>null</c> on one that points to another.</summary>
    public int? Number => (int?)Json["number"];

    /// <summary>What a finding is called on screen.</summary>
    /// <param name="number">Its number.</param>
    public static string NameOf(int number) => $"F{number}";

    public bool IsNamed(string text) => Number is { } number && NameOf(number).Equals(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>The number of the finding it repeats.</summary>
    public int? SameAs => (int?)Json["sameAs"];

    public string? Reason => (string?)Json["reason"];

    /// <summary>Whether it was skipped with its whole leg, and so never shown.</summary>
    public bool IsSkippedWhole => Reason is HandsOn.Answer.AreaSkipped or HandsOn.Answer.PassSkipped;

    public string? Log => (string?)Json["log"];

    public IEnumerable<string> Images => (Json["images"]?.AsArray() ?? []).Select(image => (string)image!);

    public JsonNode? Build => Json["build"];

    public string? ShownAt => (string?)Json["shownAt"];

    public string? AnsweredAt => (string?)Json["answeredAt"];

    /// <summary>The issue <c>/hands-on-report</c> made of the finding, or joined it to; <c>null</c> without one.</summary>
    public int? Issue => (int?)Json["issue"];

    /// <summary>Why nothing is to be done about the finding; <c>null</c> when that was not decided.</summary>
    public string? Dropped => (string?)Json["dropped"];

    /// <summary>When the finding this result verifies was answered; <c>null</c> on a run's own result.</summary>
    public string? Verifies => (string?)Json["verifies"];

    /// <summary>What tells it from its report's other results: its id, and on one that verifies a finding, which.</summary>
    public string Key => KeyOf(Id, Verifies);

    /// <summary>The key of an answer.</summary>
    /// <param name="id">Its check's id.</param>
    /// <param name="verifies">When the finding it verifies was answered; <c>null</c> without one.</param>
    public static string KeyOf(string id, string? verifies) => verifies is null ? id : $"{id} {verifies}";

    public bool IsFinding => Answer == AnswerKinds.Finding;

    /// <summary>Whether it is a finding on a blocking check, one that repeats another included.</summary>
    public bool IsBlockingFinding => IsFinding && IsBlocking;

    /// <summary>A report's order: the blocking findings, the other findings, the rest.</summary>
    public int Order => Answer switch
    {
        AnswerKinds.Finding when IsBlockingFinding => 0,
        AnswerKinds.Finding => 1,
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
        var result = new Result(json);
        result.Set(("needs", check.Needs), ("verifies", check.Verifies?.Finding.Result.AnsweredAt), ("issue", answer.Kind == AnswerKinds.Skip ? null : check.Verifies?.Finding.Issue));
        result.Say(answer);
        result.Set(("shownAt", evidence?.ShownAt), ("log", evidence?.Log));
        result.Attach(evidence?.Images ?? []);
        json["knobs"] = status?["knobs"]?.DeepClone();
        json["build"] = status?["build"]?.DeepClone();
        json["answeredAt"] = at;
        return result;
    }

    /// <summary>The check it answered, as it was recorded.</summary>
    public Check AsCheck() => new(Id, Do + Text, $"{See}", IsBlocking) { Refs = [.. Refs], Needs = Needs };

    /// <summary>Puts in what an answer says beside its kind.</summary>
    /// <param name="answer">The answer.</param>
    public void Say(Answer answer) => Set(("finding", answer.Finding), ("sameAs", answer.SameAs), ("reason", answer.Reason));

    /// <summary>Makes <paramref name="images"/> its images.</summary>
    /// <param name="images">The images, relative to the report's folder.</param>
    public void Attach(IReadOnlyList<string> images) => Set(("images", images.Count > 0 ? RunReport.Listed(images) : null));

    /// <summary>Sets each field, or takes it out when it has no value.</summary>
    /// <param name="fields">The fields.</param>
    public void Set(params (string Name, JsonNode? Value)[] fields)
    {
        foreach (var (name, value) in fields)
        {
            if (value is null)
                Json.Remove(name);
            else
                Json[name] = value;
        }
    }
}

/// <summary>What a new report says of its run.</summary>
/// <param name="Device">The device.</param>
/// <param name="Scope">The scope's name; <c>null</c> on one that asks findings again.</param>
/// <param name="Build">The testbed's build.</param>
internal sealed record RunDetails(Device Device, string? Scope, JsonNode? Build)
{
    /// <summary>The ids of the picked areas; <c>null</c> for every area.</summary>
    public IEnumerable<string>? Areas { get; init; }

    /// <summary>The ids of the checks it was started for; <c>null</c> when none were named.</summary>
    public IEnumerable<string>? Checks { get; init; }

    /// <summary>The file name of the report whose findings it asks again; <c>null</c> on a run.</summary>
    public string? Verifies { get; init; }
}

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

    /// <summary>The id of its device.</summary>
    public string? Device => (string?)document["device"];

    public string? Scope => (string?)document["scope"];

    /// <summary>The ids of the picked areas; <c>null</c> when the run covers every area.</summary>
    public IEnumerable<string>? Areas => document["areas"]?.AsArray().Select(area => (string)area!);

    /// <summary>The ids of the checks the run was started for; <c>null</c> when none were named.</summary>
    public IEnumerable<string>? Checks => document["checks"]?.AsArray().Select(check => (string)check!);

    /// <summary>The file name of the report whose findings this one asks again; <c>null</c> for a run's own report.</summary>
    public string? Verifies => (string?)document["verifies"];

    public string? Os => (string?)document["os"];

    public string? Browser => (string?)document["browser"];

    public string? Started => (string?)document["started"];

    public JsonNode? Build => document["build"];

    /// <summary>The build a result was answered on: its own, <c>null</c> when that was unreadable, or the report's when it records none.</summary>
    /// <param name="result">One of its results.</param>
    public JsonNode? BuildOf(Result result) => result.Json.ContainsKey("build") ? result.Build : Build;

    public bool IsFinished => document["finished"] is not null;

    public IEnumerable<Result> Results => ResultArray.Select(result => new Result(result!.AsObject()));

    /// <summary>The <see cref="Result.Key"/> of each result.</summary>
    public IReadOnlySet<string> AnsweredKeys => Results.Select(result => result.Key).ToHashSet();

    /// <summary>How often each kind was answered, as a run's end says it.</summary>
    public string Counts => string.Join(
        ", ", AnswerKinds.All.Select(kind => $"{Results.Count(result => result.Answer == kind)} {(Verifies is null ? kind : AnswerKinds.Verifying(kind))}"));

    /// <summary>The findings with a line of their own, newest first.</summary>
    public IEnumerable<Result> Findings => Results.Where(result => result.Number is not null).OrderByDescending(result => result.Number);

    private JsonArray ResultArray => document["results"]!.AsArray();

    /// <summary>The time as a report writes it.</summary>
    /// <param name="clock">The clock.</param>
    public static string Now(TimeProvider clock) => clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static JsonArray Listed(IEnumerable<string> words) => [.. words.Select(word => JsonValue.Create(word))];

    /// <summary>Reads a report.</summary>
    /// <param name="path">Its file.</param>
    /// <exception cref="ToolStopException">The file is damaged.</exception>
    public static RunReport Load(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { AllowDuplicateProperties = false }) is JsonObject document && HoldsResults(document)
                ? new(path, document)
                : throw new ToolStopException($"the report {path} is damaged: it holds no list of results");
        }
        catch (JsonException e)
        {
            throw new ToolStopException($"the report {path} is damaged: {e.Message}");
        }
    }

    private static bool HoldsResults(JsonObject document)
        => document["results"] is JsonArray results && results.All(result => result is JsonObject fields && fields["id"]?.GetValueKind() == JsonValueKind.String);

    /// <summary>The report the maintainer or a skill named.</summary>
    /// <param name="path">Its file.</param>
    /// <exception cref="ToolStopException">There is no report, or it is damaged.</exception>
    public static RunReport LoadNamed(string path)
    {
        try
        {
            return Load(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ToolStopException)
        {
            throw new ToolStopException($"{path} is not a report");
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

    /// <summary>Takes a result out, and puts <paramref name="by"/> in when it was answered anew.</summary>
    /// <param name="old">The result.</param>
    /// <param name="by">The new one.</param>
    /// <returns>The images of the old one that belong to no result any more.</returns>
    public IReadOnlyList<string> Replace(Result old, Result? by)
    {
        ResultArray.Remove(old.Json);
        var left = HandOver(old);
        Add(by is null ? [] : [by]);
        return left;
    }

    /// <summary>Changes what a result says and shows, and nothing else of it.</summary>
    /// <param name="result">The result.</param>
    /// <param name="answer">What it says, of the same kind.</param>
    /// <param name="images">Its images.</param>
    public void Change(Result result, Answer answer, IReadOnlyList<string> images)
    {
        result.Say(answer);
        result.Attach(images);
        Number(result);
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
        Write();
    }

    /// <summary>Makes a finding one that repeats another; its images stay with whichever result keeps its line, or else with it.</summary>
    /// <param name="result">The finding.</param>
    /// <param name="answer">Which it repeats.</param>
    public void Repeat(Result result, Answer answer)
    {
        result.Attach(HandOver(result));
        result.Say(answer);
        Save();
    }

    /// <summary>What a finding says, its own line or that of the one it repeats.</summary>
    /// <param name="result">The finding.</param>
    public string? LineOf(Result result) => result.SameAs is { } number ? Findings.ToDictionary(other => other.Number!.Value, other => other.Finding)[number] : result.Finding;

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

    /// <summary>Writes the report, with what <see cref="Record"/> wrote in its file since it was read.</summary>
    /// <exception cref="ToolStopException">The file was damaged since.</exception>
    public void Save()
    {
        if (File.Exists(path))
            TakeOverRecorded();
        Write();
    }

    private void TakeOverRecorded()
    {
        foreach (var recorded in Load(path).Results.Where(result => result.Issue is not null || result.Dropped is not null))
        {
            Results.FirstOrDefault(result => result.Key == recorded.Key && result.AnsweredAt == recorded.AnsweredAt)
                ?.Set(("issue", recorded.Issue), ("dropped", recorded.Dropped));
        }
    }

    private void Write()
    {
        File.WriteAllText($"{path}.part", document.ToJsonString(Format) + "\n");
        File.Move($"{path}.part", path, overwrite: true);
    }

    private void Insert(Result result)
    {
        Number(result);
        ResultArray.Insert(Results.Count(other => other.Order <= result.Order), result.Json);
    }

    /// <summary>Gives a finding with a line of its own the next number, unless it has one.</summary>
    /// <param name="result">The result.</param>
    private void Number(Result result)
    {
        if (result.Finding is not null && result.Number is null)
            result.Set(("number", (Findings.FirstOrDefault()?.Number ?? 0) + 1));
    }

    /// <summary>Moves a finding's line, number and images to the earliest that repeats it.</summary>
    /// <param name="from">The finding.</param>
    /// <returns>The images, when none repeats it.</returns>
    private IReadOnlyList<string> HandOver(Result from)
    {
        var heir = from.Number is { } number
            ? Results.Where(result => result.SameAs == number).MinBy(result => result.AnsweredAt, StringComparer.Ordinal)
            : null;
        if (heir is null)
        {
            from.Set(("number", null));
            return [.. from.Images];
        }

        heir.Say(new Answer(AnswerKinds.Finding) { Finding = from.Finding });
        heir.Set(("number", from.Number));
        heir.Attach([.. heir.Images, .. from.Images]);
        from.Set(("number", null));
        return [];
    }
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
    /// <param name="os">The device's OS and version.</param>
    /// <param name="browser">Its browser and version.</param>
    /// <param name="started">When the run started.</param>
    public RunReport Start(RunDetails run, string os, string browser, string started)
    {
        var folder = Path.Combine(root, run.Device.Id);
        Directory.CreateDirectory(folder);
        var document = new JsonObject
        {
            ["device"] = run.Device.Id,
            ["deviceName"] = run.Device.Name,
            ["scope"] = run.Scope,
            ["os"] = os,
            ["browser"] = browser,
            ["build"] = run.Build?.DeepClone(),
            ["started"] = started,
            ["finished"] = null,
            ["results"] = new JsonArray(),
        };
        if (run.Areas is not null)
            document["areas"] = RunReport.Listed(run.Areas);
        if (run.Checks is not null)
            document["checks"] = RunReport.Listed(run.Checks);
        if (run.Verifies is not null)
            document["verifies"] = run.Verifies;
        var name = started.Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        var report = new RunReport(Path.Combine(folder, $"{name}.json"), document);
        report.Save();
        return report;
    }
}
