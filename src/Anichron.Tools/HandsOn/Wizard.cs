using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Anichron.Tools.HandsOn;

/// <summary>Where the wizard reads and writes, and its timer's tick.</summary>
/// <param name="Checks">The checks file.</param>
/// <param name="Reports">The reports folder.</param>
/// <param name="Tick">The timer's tick in seconds, as given.</param>
internal sealed record HandsOnSettings(string Checks, string Reports, string? Tick);

/// <summary>The terminal and testbed a run talks to.</summary>
/// <param name="Keys">The maintainer's keys and lines.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Error">Where failures go, each after the tool's name.</param>
/// <param name="Testbed">The running testbed.</param>
/// <param name="Git">The checkout, to tell how far the build is behind master.</param>
/// <param name="Clock">Every timestamp.</param>
internal sealed record WizardSeams(
    IKeys Keys, TextWriter Output, TextWriter Error, ITestbed Testbed, IHandsOnGit Git, TimeProvider Clock);

/// <summary>
/// The hands-on wizard: walks the maintainer through the checks file on one device, against the running testbed, and
/// writes the run's report, its logs and images beside it (<c>tools/hands-on/README.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// A run asks for the device; when that device has unfinished reports, a menu lists them, to resume or abandon one or
/// start a new run. A resume goes on at the next unanswered check, with the report's scope, its areas, its progress and
/// the area's answers to undo; an abandon marks the report finished. A new run has the testbed pull the latest build and
/// offers to reload onto it, offers the testbed's baseline, then asks for the scope (<see cref="Scopes"/>), the areas
/// and the OS and browser versions. Either way, before the first check the testbed's API and Worker must run, fast mode
/// left on is offered to be ended, and <c>scripts/testbed.sh phone</c> must succeed. An area the run leaves out is not
/// shown, set up or recorded.
/// </para>
/// <para>
/// Each area opens with its summary and the state to start in; then the wizard runs its setup (a failed one is tried
/// again, or the area skipped after its reset), asks each check and ends with "Anything else?", which the report then
/// lists in <c>areasDone</c>. Each prompt shows its keys. An issue or note takes dragged-in images, moved into the report's
/// folder, and every answer but ok, and an ok to a check whose command ran, saves the commands' output and the testbed's
/// logs from when the check was shown. The reset of an area whose
/// setup ran runs at its end and on every exit. The report is written after every answer and undo.
/// </para>
/// <para>
/// A run walked to its end prints the report's path, the count of each answer, the blocking checks answered with an issue,
/// and the <c>/hands-on-report</c> command for the report.
/// </para>
/// </remarks>
/// <param name="settings">Where it reads and writes.</param>
/// <param name="seams">What it talks to.</param>
internal sealed partial class Wizard(HandsOnSettings settings, WizardSeams seams)
{
    private static Scope[] Scopes => [
        new("blocking", "blocking checks only", (check, _) => (bool)check["blocking"]!),
        new("all", "all checks", (_, _) => true),
        new(
            "since-last",
            "since the last report: issues, skips, new and rewritten checks",
            (check, previous) => !previous.TryGetValue((string)check["id"]!, out var last)
                || last.Answer is "issue" or "skip"
                || last.Text != (string)check["text"]!),
    ];

    private static (string Key, string Name)[] Services => [("api", "API"), ("worker", "Worker")];
    private static Scope? ScopeNamed(string? name) => Scopes.FirstOrDefault(known => known.Name == name);

    private const string areaSkipped = "area skipped";

    private static string[] AnswerKinds => ["ok", "issue", "note", "skip"];

    private readonly List<Answered> answers = [];
    private readonly StringBuilder commandLog = new();
    private JsonNode checks = new JsonObject();
    private TimeSpan tick;
    private Run? run;
    private Dictionary<string, LatestAnswer> previous = [];
    private int total;
    private int areasToAsk;
    private int asked;
    private int areaNumber;
    private int position;
    private int? pendingReset;
    private bool resetFailed;

    private TextWriter Out => seams.Output;

    private string ResumeHint => $"Run scripts/hands-on.sh again to resume {Current.Report}.\n";

    private Run Current => run!;

    private Task SayAsync(string text) => Out.WriteAsync(text.AsMemory(), CancellationToken.None);

    private Task ErrAsync(string line) => seams.Error.WriteLineAsync(line.AsMemory(), CancellationToken.None);

    private static JsonSerializerOptions Json => new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Validates the checks file: 0 valid; a <see cref="ToolStopException"/> names what is not.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<int> CheckAsync(CancellationToken ct)
    {
        await ValidateAsync(ct);
        return 0;
    }

    /// <summary>Runs the wizard and returns its exit code: 0 done or quit, 1 a reset failed.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A step failed, or a file could not be read or written.</exception>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        try
        {
            await WalkAsync(ct);
        }
        catch (QuitException)
        {
            await SayAsync(run is null ? "\nStopped.\n" : $"\nStopped. {ResumeHint}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && run is not null)
        {
            await SayAsync($"\n{ResumeHint}");
            throw;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new ToolStopException(e.Message);
        }
        finally
        {
            await ResetAsync(CancellationToken.None);
        }

        return resetFailed ? 1 : 0;
    }

    private async Task ValidateAsync(CancellationToken ct)
    {
        try
        {
            checks = JsonNode.Parse(await File.ReadAllTextAsync(settings.Checks, ct))!;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new ToolStopException($"{settings.Checks} is not valid JSON");
        }

        var commands = await seams.Testbed.CommandsAsync(ct)
            ?? throw new ToolStopException($"cannot read the commands' arguments from {seams.Testbed.Path}");
        var cases = await seams.Testbed.CasesAsync(ct)
            ?? throw new ToolStopException($"cannot read the cases' ids from {seams.Testbed.Path}");
        var errors = Checks.Validate(checks, commands, cases);
        if (errors.Count > 0)
            throw new ToolStopException(string.Join('\n', errors));
    }

    private async Task WalkAsync(CancellationToken ct)
    {
        await ValidateAsync(ct);
        tick = Tick(settings.Tick ?? "1");
        var devices = checks["devices"]!.AsObject().ToList();
        await StartAsync((await PickAsync("Device?", devices, device => $"{device.Value}", ct)).Key, ct);
        previous = Latest(Current.Device);
        var areas = Areas.Count;
        for (var i = 0; i < areas; i++)
        {
            var n = InScope(Current, previous, i).Count;
            total += n;
            if (n > 0)
                areasToAsk++;
        }

        for (var i = 0; i < areas; i++)
            await RunAreaAsync(i, ct);
        Write(document => document["finished"] = Now());
        await SayAsync(Ending());
    }

    private string Ending()
    {
        var results = Load()["results"]!.AsArray().Select(result => result!).ToList();
        var counts = AnswerKinds.Select(answer => $"{results.Count(result => (string?)result["answer"] == answer)} {answer}");
        var blocking = results.Where(IsBlockingIssue).Select(result => (string)result["id"]!).ToList();
        return $"\nReport: {Current.Report}\n"
            + $"Answers: {string.Join(", ", counts)}\n"
            + $"Blocking issues: {(blocking.Count > 0 ? string.Join(", ", blocking) : "none")}\n"
            + $"Turn it into issues with:\n/hands-on-report {Current.Report}\n";
    }

    private static TimeSpan Tick(string text)
        => Seconds().IsMatch(text) && double.Parse(text, CultureInfo.InvariantCulture) is > 0 and var seconds
            ? TimeSpan.FromSeconds(seconds)
            : throw new ToolStopException($"HANDS_ON_TICK is not a number of seconds above 0: {text}");

    private JsonArray Areas => checks["areas"]!.AsArray();

    private string Now() => seams.Clock.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private async Task<T> PickAsync<T>(string prompt, IReadOnlyList<T> options, Func<T, string> label, CancellationToken ct)
    {
        for (var i = 0; i < options.Count; i++)
            await SayAsync($"  {i + 1} {label(options[i])}\n");
        while (true)
        {
            var answer = await AskAsync(prompt, ct);
            if (Numbered(answer, options) is [var option])
                return option;
        }
    }

    private async Task<IReadOnlyList<string>?> PickAreasAsync(string device, Scope scope, CancellationToken ct)
    {
        var latest = Latest(device);
        var options = Enumerable.Range(0, Areas.Count).Where(i => ToAsk(device, scope, latest, i).Count > 0).Select(i => Areas[i]!).ToList();
        if (options.Count == 0)
            return null;
        for (var i = 0; i < options.Count; i++)
            await SayAsync($"  {i + 1} {options[i]["name"]}\n");
        while (true)
        {
            var words = (await AskAsync("Areas (numbers, Enter for all)?", ct)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return null;
            var picked = words.SelectMany(word => Numbered(word, options)).ToList();
            if (picked.Count == words.Length)
                return [.. options.Where(picked.Contains).Select(area => (string)area["id"]!)];
        }
    }

    private static IReadOnlyList<T> Numbered<T>(string answer, IReadOnlyList<T> options)
        => Digits().IsMatch(answer) && int.TryParse(answer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= options.Count
            ? [options[n - 1]]
            : [];

    private IEnumerable<string> DeviceReports(string device)
        => Directory.Exists(Path.Combine(settings.Reports, device))
            ? Directory.GetFiles(Path.Combine(settings.Reports, device), "*.json").Order(StringComparer.Ordinal)
            : [];

    private async Task StartAsync(string device, CancellationToken ct)
    {
        if (await PickUnfinishedAsync(device, ct) is { } unfinished)
        {
            var resumed = Load(unfinished);
            var name = (string?)resumed["scope"];
            var resumedScope = ScopeNamed(name) ?? throw new ToolStopException($"{unfinished} has an unknown scope: {name}");
            var resumedAreas = PickedAreas(resumed);
            if (resumedAreas?.Find(id => Areas.All(area => (string)area!["id"]! != id)) is { } unknown)
                throw new ToolStopException($"{unfinished} has an unknown area: {unknown}");
            run = new Run(unfinished, device, resumedScope, resumedAreas);
            await SayAsync($"Resuming {unfinished} ({name}{(resumedAreas is null ? "" : $"; {string.Join(", ", resumedAreas)}")}).\n");
            var now = await RunningStatusAsync(ct);
            if (!JsonNode.DeepEquals(now["build"], resumed["build"]))
                await SayAsync($"The testbed runs another build than the report records: {now["build"]!.ToJsonString()}\n");
            await PrepareAsync(now, ct);
            return;
        }

        await LatestBuildAsync(await RunningStatusAsync(ct), ct);
        await BaselineAsync(ct);
        var status = await RunningStatusAsync(ct);
        await PrepareAsync(status, ct);
        var scope = await PickAsync("Scope?", Scopes, option => option.Choice, ct);
        var areas = await PickAreasAsync(device, scope, ct);
        var os = await AskAsync("OS and version?", ct);
        var browser = await AskAsync("Browser and version (or the app)?", ct);
        var started = Now();
        Directory.CreateDirectory(Path.Combine(settings.Reports, device));
        run = new Run(
            Path.Combine(settings.Reports, device, started.Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal) + ".json"),
            device,
            scope,
            areas);
        var report = new JsonObject
        {
            ["device"] = device,
            ["deviceName"] = (string)checks["devices"]![device]!,
            ["scope"] = scope.Name,
            ["os"] = os,
            ["browser"] = browser,
            ["build"] = status["build"]?.DeepClone(),
            ["started"] = started,
            ["finished"] = null,
            ["results"] = new JsonArray(),
        };
        if (areas is not null)
            report["areas"] = new JsonArray([.. areas.Select(id => JsonValue.Create(id))]);
        Save(Current.Report, report);
    }

    private async Task<string?> PickUnfinishedAsync(string device, CancellationToken ct)
    {
        while (true)
        {
            var unfinished = DeviceReports(device).Where(file => Load(file)["finished"] is null).Reverse().ToList();
            if (unfinished.Count == 0)
                return null;
            await SayAsync("Unfinished runs:\n");
            var picked = await PickAsync("Which run?", [.. unfinished, null], file => file is null ? "start a new run" : Progress(file, device), ct);
            if (picked is null)
                return null;
            var key = await ChooseAsync("Enter resume  a abandon  b back  q stop", "_abq", 0, ct);
            if (key.IsEnter)
                return picked;
            if (key.Key == 'q')
                throw Stopped();
            if (key.Key == 'a')
                await AbandonAsync(picked);
        }
    }

    private string Progress(string file, string device)
    {
        var report = Load(file);
        var name = (string?)report["scope"];
        var build = string.Join(", ", Services.Select(service => $"{service.Key} {ShortRevision(report["build"]?[service.Key])}"));
        return $"started {report["started"]}, {(ScopeNamed(name) is { } scope ? Counts(new Run(file, device, scope, PickedAreas(report))) : $"{name}: unknown scope")}, {build}";
    }

    private string Counts(Run target)
    {
        var latest = Latest(target.Device);
        var answered = AnsweredIds(target);
        var inScope = Enumerable.Range(0, Areas.Count).SelectMany(area => InScope(target, latest, area)).ToList();
        return $"{target.Scope.Choice}: {inScope.Count(check => answered.Contains((string)check["id"]!))} of {inScope.Count} answered";
    }

    private static string ShortRevision(JsonNode? image)
        => (string?)image?["revision"] is { } revision ? string.Concat(revision.Take(7)) : "none";

    private Task AbandonAsync(string file)
    {
        var report = Load(file);
        report["finished"] = Now();
        report["abandoned"] = true;
        Save(file, report);
        return SayAsync($"Abandoned {file}.\n");
    }

    private async Task<JsonObject> RunningStatusAsync(CancellationToken ct)
    {
        var status = await seams.Testbed.StatusAsync(ct)
            ?? throw new ToolStopException("cannot read the testbed's status: run scripts/testbed.sh first");
        string[] stopped = [.. Services.Where(service => status["build"]?[service.Key] is null).Select(service => service.Name)];
        if (stopped.Length > 0)
        {
            throw new ToolStopException(
                $"the testbed's {string.Join(" and ", stopped)} {(stopped.Length > 1 ? "aren't" : "isn't")} running: "
                + "run scripts/testbed.sh first (a branch run with its DEVICE_API_IMAGE)");
        }

        return status;
    }

    private async Task PrepareAsync(JsonObject status, CancellationToken ct)
    {
        if (status["knobs"] is JsonObject { Count: > 0 } knobs)
        {
            await SayAsync($"The testbed is still in fast mode: {string.Join(", ", knobs.Select(knob => $"{knob.Key}={knob.Value}"))}\n");
            var key = await ChooseAsync("Enter scripts/testbed.sh normal  s keep fast mode", "_s", 0, ct);
            if (key.IsEnter && !await TestbedRunAsync(["normal"], ct))
                throw new ToolStopException("fast mode could not be ended");
        }

        if (!await TestbedRunAsync(["phone"], ct))
            throw new ToolStopException("the testbed's URL can't be opened");
    }

    private async Task<JsonObject?> AnswerStatusAsync(CancellationToken ct)
    {
        var status = await seams.Testbed.StatusAsync(ct);
        if (status is null)
            await SayAsync("  the testbed's status could not be read; recorded without its knobs and build\n");
        return status;
    }

    private static void Stamp(JsonObject result, JsonObject? status, string at)
    {
        result["knobs"] = status?["knobs"]?.DeepClone();
        result["build"] = status?["build"]?.DeepClone();
        result["answeredAt"] = at;
    }

    private async Task BaselineAsync(CancellationToken ct)
    {
        while ((await ChooseAsync("Enter baseline  s skip", "_s", 0, ct)).IsEnter && !await TestbedRunAsync(["baseline"], ct))
            await SayAsync("  the baseline failed\n");
    }

    private async Task LatestBuildAsync(JsonObject status, CancellationToken ct)
    {
        await SayAsync("Pulling the latest build:\n");
        if (await seams.Testbed.PullAsync(ct) is not { } pulled)
        {
            await SayAsync("The latest build couldn't be checked; going on with the running one.\n");
            return;
        }

        var changed = pulled
            .Where(entry => entry.Value is not null
                && (string?)entry.Value["revision"] != (string?)status["build"]?[entry.Key]?["revision"])
            .Select(entry => $"  {entry.Key}: {(string?)status["build"]?[entry.Key]?["revision"] ?? "none"} running, "
                + $"{(string?)entry.Value!["revision"] ?? "none"} pulled")
            .ToList();
        if (changed.Count > 0)
        {
            await SayAsync($"A newer build arrived:\n{string.Join('\n', changed)}\n");
            var key = await ChooseAsync("Enter reload  s keep current", "_s", 0, ct);
            if (key.IsEnter && !await TestbedRunAsync(["reload"], ct))
                throw new ToolStopException("the reload failed");
        }

        if ((string?)pulled["worker"]?["revision"] is not { Length: > 0 } revision)
            return;
        if (await seams.Git.FetchMasterAsync(ct) && await seams.Git.CommitsBehindMasterAsync(revision, ct) is { } behind and > 0)
        {
            await SayAsync(behind == 1
                ? "edge is 1 commit behind origin/master; CI may still be publishing.\n"
                : $"edge is {behind} commits behind origin/master; CI may still be publishing.\n");
        }
    }

    private Dictionary<string, LatestAnswer> Latest(string device)
    {
        var latest = new Dictionary<string, LatestAnswer>();
        var results = DeviceReports(device)
            .Select(Load)
            .Where(report => report["finished"] is not null)
            .SelectMany(report => report["results"]!.AsArray())
            .OrderBy(result => (string?)result!["answeredAt"], StringComparer.Ordinal);
        foreach (var result in results)
            latest[(string)result!["id"]!] = new LatestAnswer((string)result["answer"]!, (string?)result["text"]);
        return latest;
    }

    private static List<string>? PickedAreas(JsonObject report) => report["areas"]?.AsArray().Select(area => (string)area!).ToList();

    private List<JsonNode> InScope(Run target, Dictionary<string, LatestAnswer> latest, int area)
        => target.Areas?.Contains((string)Areas[area]!["id"]!) == false ? [] : ToAsk(target.Device, target.Scope, latest, area);

    private List<JsonNode> ToAsk(string device, Scope scope, Dictionary<string, LatestAnswer> latest, int area)
    {
        var all = Areas[area]!["checks"]!.AsArray().Select(check => check!);
        return
        [
            .. all.Where(check => !check.AsObject().ContainsKey("notCovered")
                && check["devices"]!.AsArray().Any(d => (string?)d == device)
                && scope.Asks(check, latest)),
        ];
    }

    private static HashSet<string> AnsweredIds(Run target) => [.. Load(target.Report)["results"]!.AsArray().Select(result => (string)result!["id"]!)];

    private int Next(List<JsonNode> list, int from)
    {
        var answered = AnsweredIds(Current);
        while (from < list.Count && answered.Contains((string)list[from]["id"]!))
            from++;
        return from;
    }

    private List<Answered> Resumed(string areaId, List<JsonNode> list)
    {
        var ids = list.ConvertAll(check => (string)check["id"]!);
        var resumed = new List<Answered>();
        foreach (var result in Load()["results"]!.AsArray().Select(result => result!.AsObject()))
        {
            if ((string)result["area"]! != areaId || (string?)result["reason"] == areaSkipped)
                continue;
            var at = ids.IndexOf((string)result["id"]!);
            var images = result["images"]?.AsArray() ?? [];
            resumed.Add(new Answered(result, at < 0 ? ids.Count : at, (string?)result["log"], [.. images.Select(image => ((string?)null, (string)image!))]));
        }

        return [.. resumed.OrderBy(answered => (string)answered.Result["answeredAt"]!, StringComparer.Ordinal).ThenBy(answered => answered.Position)];
    }

    private async Task RunAreaAsync(int i, CancellationToken ct)
    {
        var list = InScope(Current, previous, i);
        var area = Areas[i]!;
        var areaId = (string)area["id"]!;
        var name = (string)area["name"]!;
        answers.Clear();
        if (list.Count > 0)
            areaNumber++;
        position = Next(list, 0);
        if (position == list.Count && (!HasAnswers(areaId) || AreasDone().Contains(areaId)))
        {
            asked += list.Count;
            return;
        }

        if (position < list.Count)
        {
            await SayAsync($"\n== {name} (area {areaNumber} of {areasToAsk}) ==\n{area["summary"]}\nStart in: {area["startIn"]}\n");
            var start = await ChooseAsync("Enter start  s skip area  q stop", "_sq", 0, ct);
            if (start.Key == 's')
            {
                await SkipAreaAsync(areaId, list, ct);
                asked += list.Count;
                return;
            }

            if (start.Key == 'q')
                throw Stopped();
        }
        else
        {
            await SayAsync($"\n== {name} ==\nTap around: {area["tapAround"]}\n");
        }

        answers.AddRange(Resumed(areaId, list));
        var setUp = false;
        while (true)
        {
            if (position == list.Count)
            {
                var outcome = await AnythingElseAsync(areaId, ct);
                if (outcome == Outcome.Done)
                    break;
                if (outcome == Outcome.Undo)
                    await UndoAsync();
            }
            else if (!setUp && !await SetUpAsync(i, ct))
            {
                await ResetAsync(ct);
                await SkipAreaAsync(areaId, list, ct);
                asked += list.Count;
                return;
            }
            else
            {
                setUp = true;
                if (!await AskCheckAsync(areaId, name, list[position], list.Count, asked + position + 1, ct))
                    await UndoAsync();
                else if ((position = Next(list, position + 1)) == list.Count)
                    await SayAsync($"\nTap around: {area["tapAround"]}\n");
            }
        }

        Write(document => Done(document, areaId));
        await ResetAsync(ct);
        asked += list.Count;
    }

    private bool HasAnswers(string areaId) => Load()["results"]!.AsArray().Any(result => (string)result!["area"]! == areaId);

    private static void Done(JsonObject document, string areaId)
    {
        var done = (document["areasDone"] ??= new JsonArray()).AsArray();
        if (!done.Any(area => (string)area! == areaId))
            done.Add(areaId);
    }

    private HashSet<string> AreasDone() => [.. (Load()["areasDone"]?.AsArray() ?? []).Select(area => (string)area!)];

    private async Task<bool> SetUpAsync(int i, CancellationToken ct)
    {
        pendingReset = i;
        foreach (var command in Commands(Areas[i]!["setup"]))
        {
            while (!await TestbedRunAsync(command, ct))
            {
                await SayAsync($"  the setup {Listed(command)} failed\n");
                var key = await ChooseAsync("r try again  s skip area  q stop", "rsq", 0, ct);
                if (key.Key == 's')
                    return false;
                if (key.Key == 'q')
                    throw Stopped();
            }
        }

        return true;
    }

    private static IEnumerable<IReadOnlyList<string>> Commands(JsonNode? list)
        => list is JsonArray commands ? commands.Select(command => (IReadOnlyList<string>)[.. command!.AsArray().Select(word => (string)word!)]) : [];

    private static string Listed(IReadOnlyList<string> command) => new JsonArray([.. command.Select(word => JsonValue.Create(word))]).ToJsonString();

    private async Task SkipAreaAsync(string areaId, List<JsonNode> list, CancellationToken ct)
    {
        var answered = AnsweredIds(Current);
        var todo = list.Where(check => !answered.Contains((string)check["id"]!)).ToList();
        var status = await AnswerStatusAsync(ct);
        var at = Now();
        Write(document =>
        {
            foreach (var check in todo)
            {
                var result = Base(check, areaId);
                result["answer"] = "skip";
                result["reason"] = areaSkipped;
                Stamp(result, status, at);
                document["results"]!.AsArray().Add(result);
            }

            Done(document, areaId);
        });
    }

    private static JsonObject Base(JsonNode check, string areaId) => new()
    {
        ["id"] = check["id"]!.DeepClone(),
        ["area"] = areaId,
        ["text"] = check["text"]!.DeepClone(),
        ["blocking"] = check["blocking"]!.DeepClone(),
        ["refs"] = check["refs"]!.DeepClone(),
    };

    private async Task<bool> AskCheckAsync(string areaId, string areaName, JsonNode check, int count, int runPosition, CancellationToken ct)
    {
        var id = (string)check["id"]!;
        var command = check["command"] is JsonArray words ? (IReadOnlyList<string>)[.. words.Select(word => (string)word!)] : null;
        var ran = false;
        var wait = (int?)check["wait"] ?? 0;
        var question = new Question(Base(check, areaId), id, Now());
        commandLog.Clear();
        var blocking = (bool)check["blocking"]! ? "  (blocking)" : "";
        await SayAsync($"\n[{areaName} {position + 1}/{count} · run {runPosition}/{total}] {id}{blocking}\n{check["text"]}\n");
        var refs = check["refs"]!.AsArray().Select(r => (string)r!).ToList();
        if (refs.Count > 0)
            await SayAsync($"refs: {string.Join(' ', refs)}\n");
        if (command is not null)
            await SayAsync($"r runs: scripts/testbed.sh {string.Join(' ', command)}\n");
        var undo = answers.Count > 0;
        var (undoKey, undoLabel) = undo ? ("u", "  u undo") : ("", "");
        while (command is not null && !ran)
        {
            var key = await ChooseAsync($"r run  s skip{undoLabel}  q stop", "rsq" + undoKey, 0, ct);
            switch (key.Key)
            {
                case 'r' when await TestbedRunAsync(command, ct):
                    ran = true;
                    break;
                case 'r':
                    await SayAsync("  the command failed; r to try again\n");
                    break;
                case 's':
                    await SkipAsync(question, ct);
                    return true;
                case 'u':
                    return false;
                default:
                    throw Stopped();
            }
        }

        var timerLabel = wait > 0 ? "  t timer" : "";
        var (againKey, againLabel) = command is null ? ("", "") : ("r", "  r run again");
        var prompt = $"Enter ok  i issue  s skip  n note{againLabel}{timerLabel}{undoLabel}  q stop";
        var keys = "_isnq" + againKey + undoKey;
        var answer = await ChooseAsync(prompt, keys, wait, ct);
        while (answer.Key == 'r')
        {
            if (!await TestbedRunAsync(command!, ct))
                await SayAsync("  the command failed\n");
            answer = await ChooseAsync(prompt, keys, wait, ct);
        }

        switch (answer.Key)
        {
            case 'i' or 'n':
                await IssueOrNoteAsync(answer.Key, question, ct);
                return true;
            case 's':
                await SkipAsync(question, ct);
                return true;
            case 'u':
                return false;
            case 'q':
                throw Stopped();
            default:
                await AnswerAsync(question, new JsonObject { ["answer"] = "ok" }, [], ct);
                return true;
        }
    }

    private async Task<Outcome> AnythingElseAsync(string areaId, CancellationToken ct)
    {
        var check = new JsonObject
        {
            ["id"] = $"{areaId}.anything-else",
            ["text"] = "Anything else?",
            ["blocking"] = false,
            ["refs"] = new JsonArray(),
        };
        var (undoKey, undoLabel) = answers.Count > 0 ? ("u", "  u undo") : ("", "");
        var shown = Now();
        commandLog.Clear();
        var key = await ChooseAsync($"Anything else? i issue  n note{undoLabel}  Enter done  q stop", "_inq" + undoKey, 0, ct);
        switch (key.Key)
        {
            case 'i' or 'n':
                var k = Load()["results"]!.AsArray().Count(result => (string?)result!["id"] == $"{areaId}.anything-else") + 1;
                await IssueOrNoteAsync(key.Key, new Question(Base(check, areaId), $"{areaId}.anything-else-{k}", shown), ct);
                return Outcome.Answered;
            case 'u':
                return Outcome.Undo;
            case 'q':
                throw Stopped();
            default:
                return Outcome.Done;
        }
    }

    private async Task IssueOrNoteAsync(char key, Question question, CancellationToken ct)
    {
        JsonObject fields;
        if (key == 'i')
        {
            var seen = await AskAsync("What did you see?", ct);
            var expected = await AskAsync("What did you expect?", ct);
            fields = new JsonObject { ["answer"] = "issue", ["seen"] = seen, ["expected"] = expected };
        }
        else
        {
            fields = new JsonObject { ["answer"] = "note", ["note"] = await AskAsync("Note:", ct) };
        }

        await AnswerAsync(question, fields, await ImagesAsync(ct), ct);
    }

    private async Task SkipAsync(Question question, CancellationToken ct)
    {
        var reason = await AskAsync("Why (optional)?", ct);
        var fields = new JsonObject { ["answer"] = "skip" };
        if (reason != "")
            fields["reason"] = reason;
        await AnswerAsync(question, fields, [], ct);
    }

    private async Task<List<string>> ImagesAsync(CancellationToken ct)
    {
        var picked = new List<string>();
        while (true)
        {
            await SayAsync("Images (drag them in, Enter when done; they move beside the report)? ");
            var paths = DraggedPaths.Split(await seams.Keys.ReadLineAsync(ct) ?? throw Stopped(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (paths.Count == 0)
                return picked;
            var line = new List<string>();
            var bad = new List<string>();
            foreach (var path in paths)
            {
                if (File.Exists(path) && !picked.Contains(path) && !line.Contains(path))
                    line.Add(path);
                else
                    bad.Add(path);
            }

            if (bad.Count > 0)
                await SayAsync($"  not a file, or given twice; nothing on that line taken: {string.Join(' ', bad)}\n");
            else
                picked.AddRange(line);
        }
    }

    private async Task AnswerAsync(Question question, JsonObject fields, List<string> images, CancellationToken ct)
    {
        var (result, name, shown) = question;
        var (reportDir, stem) = (Current.Folder, Current.Stem);
        var at = Now();
        var status = await AnswerStatusAsync(ct);
        string? log = null;
        var moved = new List<(string? From, string To)>();
        if ((string?)fields["answer"] != "ok" || commandLog.Length > 0)
        {
            Directory.CreateDirectory(Path.Combine(reportDir, stem));
            log = $"{stem}/{name}.log";
            var (read, logs) = await seams.Testbed.LogsAsync(shown, at, ct);
            await File.WriteAllTextAsync(
                Path.Combine(reportDir, log),
                $"{commandLog}$ scripts/testbed.sh logs {shown} {at}\n{logs}{(read ? "" : "(the testbed's logs could not be read)\n")}",
                ct);
            foreach (var path in images)
            {
                var file = Path.GetFileName(path);
                var to = $"{stem}/{name}-{moved.Count + 1}{(file.Contains('.', StringComparison.Ordinal) ? file[file.LastIndexOf('.')..] : "")}";
                File.Move(path, Path.Combine(reportDir, to));
                moved.Add((path, to));
            }
        }

        foreach (var (key, value) in fields)
            result[key] = value?.DeepClone();
        result["shownAt"] = shown;
        if (log is not null)
            result["log"] = log;
        if (moved.Count > 0)
            result["images"] = new JsonArray([.. moved.Select(m => JsonValue.Create(m.To))]);
        Stamp(result, status, at);
        Write(document => document["results"]!.AsArray().Add(result.DeepClone()));
        answers.Add(new Answered(result, position, log, moved));
    }

    private async Task UndoAsync()
    {
        var last = answers[^1];
        answers.RemoveAt(answers.Count - 1);
        Write(document =>
        {
            var results = document["results"]!.AsArray();
            foreach (var same in results.Where(r => JsonNode.DeepEquals(r, last.Result)).ToList())
                results.Remove(same);
        });
        if (last.Log is not null)
            File.Delete(Path.Combine(Current.Folder, last.Log));
        foreach (var (from, to) in last.Images)
        {
            var at = Path.Combine(Current.Folder, to);
            if (from is null)
                await SayAsync($"  {at} stays beside the report\n");
            else if (!TryMove(at, from))
                await SayAsync($"  {from} stays at {at}\n");
        }

        await SayAsync($"  took back {last.Result["id"]}: {last.Result["answer"]}\n");
        position = last.Position;
    }

    private async Task ResetAsync(CancellationToken ct)
    {
        if (pendingReset is not { } area)
            return;
        pendingReset = null;
        foreach (var command in Commands(Areas[area]!["reset"]))
        {
            if (!await TestbedRunAsync(command, ct))
            {
                await ErrAsync($"the reset {Listed(command)} failed");
                resetFailed = true;
            }
        }
    }

    private async Task<bool> TestbedRunAsync(IReadOnlyList<string> command, CancellationToken ct)
    {
        var line = $"$ scripts/testbed.sh {string.Join(' ', command)}";
        await SayAsync($"  {line}\n");
        commandLog.Append(line).Append('\n');
        await using var logged = new StringWriter();
        await using var both = new TeeWriter(Out, logged);
        var ran = await seams.Testbed.RunAsync(command, both, ct);
        commandLog.Append(logged);
        return ran;
    }

    private async Task<string> AskAsync(string prompt, CancellationToken ct)
    {
        await SayAsync($"{prompt} ");
        return await seams.Keys.ReadLineAsync(ct) ?? throw Stopped();
    }

    private async Task<Keystroke> ChooseAsync(string prompt, string keys, int wait, CancellationToken ct)
    {
        await SayAsync($"{prompt}> ");
        while (true)
        {
            var key = await ReadAsync(null, ct);
            if (key.Key == 't' && wait > 0)
            {
                var left = wait;
                while (left > 0)
                {
                    await SayAsync($"\r\u001b[K{prompt}  {left}s left> ");
                    var during = await ReadAsync(tick, ct);
                    if (during.TimedOut)
                        left--;
                    else if (during.Key == 't')
                        left = wait;
                    else if (Allowed(during, keys))
                        return await ChosenAsync(during);
                }

                await SayAsync($"\r\u001b[K\a{prompt}> ");
            }
            else if (Allowed(key, keys))
            {
                return await ChosenAsync(key);
            }
        }
    }

    private async Task<Keystroke> ChosenAsync(Keystroke key)
    {
        await SayAsync(key.IsEnter ? "\n" : $"{key.Key}\n");
        return key;
    }

    private async Task<Keystroke> ReadAsync(TimeSpan? timeout, CancellationToken ct)
    {
        var key = await seams.Keys.ReadKeyAsync(timeout, ct);
        return key.Ended ? throw Stopped() : key;
    }

    private static bool Allowed(Keystroke key, string keys) => key.IsEnter ? keys.Contains('_', StringComparison.Ordinal) : key.Key != '_' && keys.Contains(key.Key, StringComparison.Ordinal);

    private JsonObject Load() => Load(Current.Report);

    private static JsonObject Load(string report) => JsonNode.Parse(File.ReadAllText(report))!.AsObject();

    private void Write(Action<JsonObject> change)
    {
        var document = Load();
        change(document);
        var results = document["results"]!.AsArray();
        var sorted = results.Select(result => result!.DeepClone())
            .OrderBy(ReportOrder)
            .ToList();
        results.Clear();
        foreach (var result in sorted)
            results.Add(result);
        Save(Current.Report, document);
    }

    private static bool TryMove(string from, string to)
    {
        try
        {
            File.Move(from, to);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool IsBlockingIssue(JsonNode result) => (string?)result["answer"] == "issue" && (bool)result["blocking"]!;

    private static int ReportOrder(JsonNode result)
    {
        if (IsBlockingIssue(result))
            return 0;
        return (string?)result["answer"] == "issue" ? 1 : 2;
    }

    private static void Save(string report, JsonObject document)
    {
        File.WriteAllText($"{report}.part", document.ToJsonString(Json) + "\n");
        File.Move($"{report}.part", report, overwrite: true);
    }

    [GeneratedRegex(@"\A[0-9]*\.?[0-9]+\z")]
    private static partial Regex Seconds();

    [GeneratedRegex(@"\A[0-9]+\z")]
    private static partial Regex Digits();

    private enum Outcome
    {
        Answered = 0,
        Undo = 1,
        Done = 2,
    }

    private sealed record Scope(string Name, string Choice, Func<JsonNode, IReadOnlyDictionary<string, LatestAnswer>, bool> Asks);

    private sealed record LatestAnswer(string Answer, string? Text);

    private sealed record Run(string Report, string Device, Scope Scope, IReadOnlyList<string>? Areas)
    {
        public string Folder => Path.GetDirectoryName(Report)!;

        public string Stem => Path.GetFileNameWithoutExtension(Report);
    }

    private sealed record Question(JsonObject Result, string Name, string Shown);

    private sealed record Answered(JsonObject Result, int Position, string? Log, List<(string? From, string To)> Images);

    private static QuitException Stopped() => new();
}
