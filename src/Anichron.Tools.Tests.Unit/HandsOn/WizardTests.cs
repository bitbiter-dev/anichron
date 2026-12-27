using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Tests.Unit.Terminal;
using System.Text.Json.Nodes;
using static Anichron.Tools.Tests.Unit.HandsOn.StartKeys;
using static Anichron.Tools.Tests.Unit.Terminal.ScriptedKeys;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class WizardTests : IAsyncDisposable
{
    private readonly ScratchDirectory work = new(Path.GetTempPath(), "hands-on-");
    private readonly string root;
    private readonly FakeTestbed testbed = new();
    private readonly Timeline timeline = new();
    private readonly FakeHandsOnGit git = new();
    private string checks;
    private IReadOnlyList<string>? named;
    private string output = "";

    public WizardTests()
    {
        root = Path.GetFullPath(work.Path);
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero));
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        checks = HandsOnFixture.Files().WriteTo(root);
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        work.Dispose();
    }

    private string Reports(string name) => Path.Combine(root, name);

    private Task<int> RunAsync(string reports, params object[] keys) => RunSignalledAsync(reports, null, CancellationToken.None, keys);

    private async Task<int> RunSignalledAsync(string reports, string? tick, CancellationToken signal, params object[] keys)
    {
        testbed.Calls.Clear();
        git.Calls.Clear();
        await using var writer = new StringWriter();
        var settings = new HandsOnSettings(checks, reports, Path.Combine(root, "home"), tick);
        var seams = new WizardSeams(new ScriptedKeys(keys), writer, new PrefixedWriter(writer, "hands-on: "), testbed, git, timeline.Clock);
        var status = await Dispatched.RunAsync("hands-on", ct => Wizard.RunAsync(settings, seams, named, ct), writer, signal);
        output = writer.ToString();
        return status;
    }

    private Action Fails(string step) => () => testbed.Failing.Add(step);

    private Action Works(string step) => () => testbed.Failing.Remove(step);

    private static string Read(string path) => File.ReadAllText(path);

    private static string ReportFile(string folder) => Directory.GetFiles(folder, "*.json").Single();

    private static JsonNode Report(string folder) => JsonNode.Parse(Read(ReportFile(folder)))!;

    private Task FinishedAsync(string name, string results, string day = "01")
        => WriteReportAsync(name, $"202601{day}T000000Z", $$"""{"device":"phone","finished":"2026-01-{{day}}T00:10:00Z","results":[{{results}}]}""");

    private Task<string> UnfinishedAsync(string name, string scope = "all", string results = "", string day = "01", string build = "null", string? areas = null)
        => WriteReportAsync(name, $"202601{day}T000000Z", HandsOnFixture.Unfinished(scope, results, day, build, areas));

    private JsonNode NewReport(string name) => JsonNode.Parse(Read(Directory.GetFiles(Path.Combine(Reports(name), "phone"), "202603*.json").Single()))!;

    private static string Answers(JsonNode report)
        => string.Join(',', report["results"]!.AsArray().Select(r => $"{r!["id"]} {r["answer"]}"));

    private static string Without(JsonNode? result, params string[] fields)
    {
        var copy = result!.DeepClone().AsObject();
        foreach (var field in fields)
            copy.Remove(field);
        return copy.ToJsonString();
    }

    private static string Stem(string folder) => Path.GetFileNameWithoutExtension(ReportFile(folder));

    private async Task<string> WriteReportAsync(string reports, string name, string text)
    {
        var phone = Path.Combine(Reports(reports), "phone");
        Directory.CreateDirectory(phone);
        var file = Path.Combine(phone, $"{name}.json");
        await File.WriteAllTextAsync(file, text, TestContext.Current.CancellationToken);
        return file;
    }

    private void Variant(Action<ChecklistFiles> change)
    {
        var changed = HandsOnFixture.Files();
        change(changed);
        checks = changed.WriteTo(Path.Combine(root, "variant"));
    }

    private void AddFirstCheck()
        => Variant(c => c.StepsOf("session").Insert(0, HandsOnFixture.Step("session.new")));

    [Fact]
    public async Task ARunOnThePhone_AsksEveryCheck_AndWritesTheReport()
    {
        var status = await RunAsync(
            Reports("all"),
            NewRun(os: "iOS 26.1", browser: "Safari 26.1") + "\nriseen A\nexpected A\n\ns\nna remark\n\n\n\niseen H\nexpected H\n\nnfine\n\n\n");

        status.Should().Be(0);
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock", "the setup, the command and the reset run in order, and an area without them runs none");
        var phone = Path.Combine(Reports("all"), "phone");
        var doc = Report(phone);
        var stem = Stem(phone);
        stem.Should().Be("20260301T100000Z", "the report is named for its start");
        new JsonObject
        {
            ["device"] = doc["device"]!.DeepClone(),
            ["deviceName"] = doc["deviceName"]!.DeepClone(),
            ["scope"] = doc["scope"]!.DeepClone(),
            ["os"] = doc["os"]!.DeepClone(),
            ["browser"] = doc["browser"]!.DeepClone(),
            ["build"] = doc["build"]!.DeepClone(),
        }.ToJsonString().Should().Be(/*lang=json,strict*/ """{"device":"phone","deviceName":"Phone","scope":"all","os":"iOS 26.1","browser":"Safari 26.1","build":{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":null}}}""");
        ((string)doc["started"]!).Should().Be("2026-03-01T10:00:00Z");
        ((string)doc["finished"]!).Should().MatchRegex(@"^2026-03-01T10:\d\d:\d\dZ$");
        Answers(doc).Should().Be(
            "session.a issue,home.a issue,session.b skip,session.anything-else note,home.b note",
            "blocking issues come first, then other issues, then the rest in file order; the device filter and notCovered leave checks out");
        var results = doc["results"]!.AsArray();
        Without(results[0], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","blocking":true,"refs":["#1"],"answer":"issue","seen":"seen A","expected":"expected A","log":"{{stem}}/session.a.log"}""");
        Without(results[2], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.b","area":"session","do":"Do B.","see":"Check B.","blocking":false,"refs":[],"answer":"skip","log":"{{stem}}/session.b.log"}""");
        Without(results[3], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.anything-else","area":"session","do":"Sign in and out.","see":"Anything else?","blocking":false,"refs":[],"answer":"note","note":"a remark","log":"{{stem}}/session.anything-else-1.log"}""");
        string.Join(',', results.Select(r => $"{r!["id"]} {r["knobs"]!.ToJsonString()}")).Should().Be(
            """session.a {"JWT__ACCESSTOKENMINUTES":"1"},home.a {},session.b {"JWT__ACCESSTOKENMINUTES":"1"},session.anything-else {"JWT__ACCESSTOKENMINUTES":"1"},home.b {}""",
            "each result records the knobs active when it was answered");
        results.Should().OnlyContain(r => string.CompareOrdinal((string)r["shownAt"]!, (string)r["answeredAt"]!) < 0);
        Directory.GetFiles(Path.Combine(phone, stem)).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Should().Equal("home.a.log", "home.b.log", "session.a.log", "session.anything-else-1.log", "session.b.log");
        var logA = Read(Path.Combine(phone, stem, "session.a.log"));
        logA.Should().Be(
            $"$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\n$ scripts/testbed.sh logs {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n"
            + $"log {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n");
        Read(Path.Combine(phone, stem, "session.b.log")).Should().NotContain("expire-session");
        output.Should().Contain("== Session (area 1 of 2) ==\nSigning in and out.\nStart in: Signed out\nEnter start  s skip area  q stop>")
            .And.Contain("== Home (area 2 of 2) ==")
            .And.Contain("[Session 1/2 · run 1/4] session.a  (blocking)")
            .And.Contain("[Home 2/2 · run 4/4] home.b")
            .And.Contain("\nDo: Do A.\nr runs: scripts/testbed.sh expire-session mira\n\n[Session 1/2 · run 1/4] session.a  (blocking)\nSee: Check A.\nrefs: #1\nr run  s skip  q stop> r")
            .And.Contain("expired 1 of mira's sessions\nEnter ok  i issue  s skip  n note  r run again  q stop> i")
            .And.Contain("Enter ok  i issue  s skip  n note  t timer  u undo  q stop>")
            .And.Contain("Tap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop>")
            .And.Contain("i\n  Esc goes back; what you typed stays\nWhat did you see? What did you expect? Images (drag them in, Enter when done; they move beside the report)? ")
            .And.EndWith(
                $"\nReport: {Path.Combine(phone, stem)}.json\n"
                + "Answers: 0 ok, 2 issue, 2 note, 1 skip\n"
                + "Blocking issues: session.a\n"
                + $"Turn it into issues with:\n/hands-on-report {Path.Combine(phone, stem)}.json\n");
        output.Split("Tap around: Sign in and out.").Should().HaveCount(2, "the area's tap-around is said once, however many notes follow it");
        output.Should().Contain("Areas (numbers, Enter for all)? OS and version? Browser and version (or the app)? ")
            .And.Contain("session.b\nSee: Check B.\nEnter ok  i issue  s skip  n note  t timer  u undo  q stop> s\n  Esc goes back; what you typed stays\nWhy (optional)? \nTap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop> n\n  Esc goes back; what you typed stays\nNote: ");
    }

    [Fact]
    public async Task TheReport_IsIndentedJson_KeepingTextAsTyped()
    {
        await RunAsync(Reports("text"), NewRun(os: "iOS <26> \"é\"", browser: "Safari & co") + "q");

        var text = Read(ReportFile(Path.Combine(Reports("text"), "phone")));
        text.Should().StartWith("{\n  \"device\": \"phone\",\n").And.EndWith("\n}\n")
            .And.Contain("\n  \"os\": \"iOS <26> \\\"é\\\"\",\n  \"browser\": \"Safari & co\",\n")
            .And.Contain("\n  \"finished\": null,\n");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"api":{"image":"api:edge"},"worker":{"image":"worker:edge","revision":null}}""", /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""", "  api: none running, new pulled")]
    [InlineData(/*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":null}}""", /*lang=json,strict*/ """{"api":{"image":"api:edge"},"worker":{"image":"worker:edge","revision":null}}""", "  api: abc running, none pulled")]
    public async Task ABuildWithoutARevision_IsSaidAsNone(string running, string pulled, string said)
    {
        testbed.Build = running;
        testbed.Pulled = pulled;

        await RunAsync(Reports("no-revision"), NewRun(preflight: "s" + NoBaseline) + "q");

        output.Should().Contain($"A newer build arrived:\n{said}\n");
    }

    [Fact]
    public async Task ABlockingRunOnTheLaptop_AsksOnlyItsBlockingChecks()
    {
        (await RunAsync(Reports("blocking"), NewRun(Laptop, Blocking) + "\nr\n\n\n")).Should().Be(0);

        var laptop = Path.Combine(Reports("blocking"), "laptop");
        var doc = Report(laptop);
        var stem = Stem(laptop);
        Answers(doc).Should().Be("session.a ok,session.c ok");
        var results = doc["results"]!.AsArray();
        results.Should().OnlyContain(r => r["shownAt"] != null, "an ok records when it was shown");
        ((string?)results[0]!["log"]).Should().Be($"{stem}/session.a.log", "an ok to a check whose command ran keeps the command's output");
        Read(Path.Combine(laptop, stem, "session.a.log")).Should().Be(
            $"$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\n$ scripts/testbed.sh logs {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n"
            + $"log {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n");
        results[1]!["log"].Should().BeNull("an ok to a check without a command keeps no log");
        Directory.GetFiles(Path.Combine(laptop, stem)).Select(Path.GetFileName).Should().Equal("session.a.log");
        output.Should().Contain("== Session (area 1 of 1) ==").And.Contain("[Session 2/2 · run 2/2] session.c").And.NotContain("== Home");
        ((string)doc["scope"]!).Should().Be("blocking");
    }

    [Fact]
    public async Task O_NoLongerAnswersOk()
    {
        await RunAsync(Reports("blocking-o"), NewRun(Laptop, Blocking) + "\nroq");

        Answers(Report(Path.Combine(Reports("blocking-o"), "laptop"))).Should().BeEmpty();
    }

    [Fact]
    public async Task ACheckRewrittenWhileItsRunIsStopped_IsAskedByTheNextRun_NotTheResumedOne()
    {
        await FinishedAsync("rewritten-stopped", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok"}""");
        await RunAsync(Reports("rewritten-stopped"), NewRun(scope: SinceLast, areas: "1") + "\n\nq");
        Variant(c => c.CheckOf("home", 0)["see"] = "Home A, rewritten.");

        (await RunAsync(Reports("rewritten-stopped"), Resume() + "\n\n\n")).Should().Be(0);

        output.Should().Contain("(since-last; home)").And.Contain("] home.b").And.NotContain("] home.a");
        await RunAsync(Reports("rewritten-stopped"), NewRun(scope: SinceLast) + "\nq");
        output.Should().Contain("[Home 1/1 · run 1/1] home.a\nSee: Home A, rewritten.\n");
    }

    [Fact]
    public async Task TheScopes_AreOfferedInOrder()
    {
        await RunAsync(Reports("scopes"), NewRun() + "q");

        output.Should().Contain("\n  1 blocking checks only\n  2 all checks\n  3 since the last report: issues, skips, new and rewritten checks\nScope? ");
    }

    [Fact]
    public async Task ANewRun_ListsTheAreasItCanAsk_AndEnterTakesThemAll()
    {
        await RunAsync(Reports("areas-all"), NewRun() + "q");

        output.Should().Contain("\nScope?   1 Session\n  2 Home\nAreas (numbers, Enter for all)? OS and version? ")
            .And.Contain("== Session (area 1 of 2) ==");
        Report(Path.Combine(Reports("areas-all"), "phone")).AsObject().ContainsKey("areas").Should().BeFalse("a report over every area names none");
    }

    [Fact]
    public async Task ARunWithPickedAreas_AsksOnlyThose_AndRecordsNothingForTheOthers()
    {
        (await RunAsync(Reports("areas-picked"), NewRun(areas: "2") + "\n\n\n\n")).Should().Be(0);

        var doc = Report(Path.Combine(Reports("areas-picked"), "phone"));
        doc["areas"]!.ToJsonString().Should().Be("""["home"]""");
        doc["areasDone"]!.ToJsonString().Should().Be("""["home"]""");
        Answers(doc).Should().Be("home.a ok,home.b ok");
        output.Should().Contain("== Home (area 1 of 1) ==").And.Contain("[Home 1/2 · run 1/2] home.a").And.NotContain("== Session");
        testbed.Changes.Should().BeEmpty("an area left out is not set up");
    }

    [Fact]
    public async Task PickedAreas_RunInTheFilesOrder_HoweverTheyAreTyped()
    {
        await RunAsync(Reports("areas-order"), NewRun(areas: " 2  1 2") + "q");

        Report(Path.Combine(Reports("areas-order"), "phone"))["areas"]!.ToJsonString().Should().Be("""["session","home"]""");
        output.Should().Contain("== Session (area 1 of 2) ==");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData("1 3")]
    [InlineData("1,2")]
    [InlineData("home")]
    [InlineData("99999999999")]
    public async Task AWrongAreasAnswer_IsAskedAgain(string wrong)
    {
        await RunAsync(Reports("areas-wrong"), NewRun(areas: $"{wrong}\n2") + "q");

        output.Should().Contain("Areas (numbers, Enter for all)? Areas (numbers, Enter for all)? OS and version?");
        Report(Path.Combine(Reports("areas-wrong"), "phone"))["areas"]!.ToJsonString().Should().Be("""["home"]""");
    }

    [Fact]
    public async Task TheAreasPrompt_ListsOnlyAreasTheDeviceAndScopeAsk()
    {
        await RunAsync(Reports("areas-blocking"), NewRun(Laptop, Blocking, areas: "2\n") + "q");

        output.Should().Contain("Scope?   1 Session\nAreas (numbers, Enter for all)? Areas (numbers, Enter for all)? OS and version?");
    }

    [Fact]
    public async Task PickedAreas_NarrowTheScope()
    {
        await FinishedAsync("areas-since", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"skip"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"issue"},{"id":"home.b","do":"Do home B.","see":"Home B.","answer":"ok"}""");

        (await RunAsync(Reports("areas-since"), NewRun(scope: SinceLast, areas: "2") + "\n\n\n")).Should().Be(0);

        Answers(NewReport("areas-since")).Should().Be("home.a ok");
    }

    [Fact]
    public async Task ARunWithNothingToAsk_SkipsTheAreasPrompt()
    {
        await FinishedAsync("areas-none", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"ok"},{"id":"home.b","do":"Do home B.","see":"Home B.","answer":"ok"}""");

        (await RunAsync(Reports("areas-none"), NewRun(scope: SinceLast, areas: null))).Should().Be(0);

        output.Should().Contain("Scope? OS and version?");
        NewReport("areas-none")["finished"].Should().NotBeNull();
    }

    [Fact]
    public async Task AResumedRun_KeepsItsAreas_AndAsksNoAreaQuestion()
    {
        await RunAsync(Reports("areas-resume"), NewRun(areas: "2") + "\n\nq");

        (await RunAsync(Reports("areas-resume"), Resume() + "\n\n\n")).Should().Be(0);

        var phone = Path.Combine(Reports("areas-resume"), "phone");
        output.Should().Contain($"Resuming {Path.Combine(phone, Stem(phone))}.json (all; home).\n").And.NotContain("Areas (numbers").And.NotContain("== Session");
        Answers(Report(phone)).Should().Be("home.a ok,home.b ok");
    }

    [Fact]
    public async Task AResumedRun_NamesEachOfItsAreas()
    {
        await RunAsync(Reports("areas-named"), NewRun(scope: Blocking, areas: "1 2") + "q");

        await RunAsync(Reports("areas-named"), Resume() + "q");

        output.Should().Contain(" (blocking; session, home).\n");
    }

    [Fact]
    public async Task AResumedRunOverAllAreas_NamesOnlyItsScope()
    {
        await RunAsync(Reports("areas-absent"), NewRun() + "q");

        await RunAsync(Reports("areas-absent"), Resume() + "q");

        output.Should().Contain(".json (all).\n");
    }

    [Fact]
    public async Task AResumedReport_LeavesOutAnAreaTheChecklistNoLongerHas()
    {
        await UnfinishedAsync("gone-area", areas: """["gone","home"]""");

        await RunAsync(Reports("gone-area"), Resume() + "q");

        output.Should().Contain(".json (all; home).\n").And.Contain("== Home (area 1 of 1) ==");
    }

    [Fact]
    public async Task AResumedReportWithNoAreaLeft_StopsTheRun()
    {
        var file = await UnfinishedAsync("no-area-left", areas: """["gone"]""");

        (await RunAsync(Reports("no-area-left"), Resume())).Should().Be(1);

        output.Should().EndWith($"q stop> \nhands-on: {file} has no area the checklist still has\n");
    }

    [Fact]
    public async Task AResumedReportWithAnUnknownScope_StopsTheRun()
    {
        var file = await UnfinishedAsync("unknown-scope", "every");

        (await RunAsync(Reports("unknown-scope"), Resume())).Should().Be(1);

        output.Should().EndWith($"Enter resume  a abandon  b back  q stop> \nhands-on: {file} has an unknown scope: every\n");
    }

    [Fact]
    public async Task UnfinishedRuns_AreListedNewestFirst_WithTheirCountsStartAndBuild()
    {
        await FinishedAsync("menu", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"issue"}""");
        await UnfinishedAsync("menu", "every", /*lang=json,strict*/ """{"id":"session.a","answer":"ok"}""", "02");
        await UnfinishedAsync(
            "menu", "since-last", /*lang=json,strict*/ """{"id":"home.b","answer":"ok"}""", "03", /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":null},"worker":null}""");
        await UnfinishedAsync(
            "menu", "blocking", "", "04", /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"1234567"}}""", """["home"]""");
        await UnfinishedAsync(
            "menu",
            "all",
            """{"id":"session.a","answer":"skip","reason":"area skipped"},{"id":"session.b","answer":"skip","reason":"area skipped"},{"id":"session.gone","answer":"ok"},{"id":"session.anything-else","answer":"note"}""",
            "05",
            /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"62ded76abcdef"},"worker":{"image":"worker:edge","revision":"0123456789"}}""");

        (await RunAsync(Reports("menu"), $"{Phone}\n")).Should().Be(0);

        output.Should().EndWith(
            "Device? Unfinished runs:\n"
            + "  1 started 2026-01-05T00:00:00Z, all checks: 2 of 4 answered, api 62ded76, worker 0123456\n"
            + "  2 started 2026-01-04T00:00:00Z, blocking checks only: 0 of 1 answered, api abc, worker 1234567\n"
            + "  3 started 2026-01-03T00:00:00Z, since the last report: issues, skips, new and rewritten checks: 1 of 2 answered, api none, worker none\n"
            + "  4 started 2026-01-02T00:00:00Z, every: unknown scope, api none, worker none\n"
            + "  5 start a new run\n"
            + "Which run? \nStopped.\n");
    }

    [Fact]
    public async Task WithNoUnfinishedRun_NoMenuIsShown()
    {
        await RunAsync(Reports("no-menu"), NewRun() + "s\n\n\n\n");

        await RunAsync(Reports("no-menu"), $"{Phone}\nq");

        output.Should().Contain("Device? Pulling the latest build:\n").And.NotContain("Unfinished runs");
    }

    [Fact]
    public async Task AnOlderUnfinishedRun_CanBeResumed()
    {
        await RunAsync(Reports("older"), NewRun() + "\nr\nq");
        var older = ReportFile(Path.Combine(Reports("older"), "phone"));
        await RunAsync(Reports("older"), NewRun(scope: Blocking, menu: "2\n") + "q");

        await RunAsync(Reports("older"), Resume(2) + "q");

        output.Should().Contain($"Enter resume  a abandon  b back  q stop> \nResuming {older} (all).\n").And.Contain("== Session (area 1 of 2) ==");
    }

    [Fact]
    public async Task ANewRun_LeavesTheUnfinishedOneAsItIs()
    {
        var reports = Reports("start-new");
        await RunAsync(reports, NewRun() + "\nr\nq");
        var file = ReportFile(Path.Combine(reports, "phone"));
        var before = Read(file);

        await RunAsync(reports, NewRun(scope: Blocking, menu: "2\n") + "q");

        Read(file).Should().Be(before);
        output.Should().Contain("Which run? Pulling the latest build:\n");
        var started = Directory.GetFiles(Path.Combine(reports, "phone"), "*.json").Single(other => other != file);
        ((string)JsonNode.Parse(Read(started))!["scope"]!).Should().Be("blocking");
    }

    [Fact]
    public async Task B_ShowsTheMenuAgain_AndQStops()
    {
        await RunAsync(Reports("back"), NewRun() + "q");
        var file = ReportFile(Path.Combine(Reports("back"), "phone"));
        var before = Read(file);

        (await RunAsync(Reports("back"), $"{Phone}\n1\nb1\nq")).Should().Be(0);

        output.Split("Unfinished runs:\n").Should().HaveCount(3);
        output.Should().EndWith("Enter resume  a abandon  b back  q stop> q\n\nStopped.\n");
        Read(file).Should().Be(before);
    }

    [Fact]
    public async Task AnAbandonedRun_IsMarkedFinished_WithNothingElseChanged_AndANewRunStarts()
    {
        var reports = Reports("abandon");
        await RunAsync(reports, NewRun() + "\nr\nq");
        var file = ReportFile(Path.Combine(reports, "phone"));
        var before = JsonNode.Parse(Read(file))!;

        await RunAsync(reports, $"{Phone}\n1\na");

        var after = JsonNode.Parse(Read(file))!;
        ((string)after["finished"]!).Should().MatchRegex(@"^2026-03-01T10:\d\d:\d\dZ$");
        ((bool)after["abandoned"]!).Should().BeTrue();
        Without(after, "finished", "abandoned").Should().Be(Without(before, "finished"));
        output.Should().Contain($"q stop> a\nAbandoned {file}.\nPulling the latest build:\n", "with nothing left, a new run starts");
        testbed.Changes.Should().BeEmpty("an abandon runs no reset");
    }

    [Fact]
    public async Task AfterAnAbandon_TheMenuShowsWhatIsLeft()
    {
        await UnfinishedAsync("left");
        var unknown = await UnfinishedAsync("left", "every", day: "02");

        await RunAsync(Reports("left"), $"{Phone}\n1\na");

        output.Should().EndWith(
            $"Abandoned {unknown}.\nUnfinished runs:\n"
            + "  1 started 2026-01-01T00:00:00Z, all checks: 0 of 4 answered, api none, worker none\n"
            + "  2 start a new run\nWhich run? \nStopped.\n");
    }

    [Fact]
    public async Task SinceTheLastReport_TakesAnAbandonedRunsAnswers_AndKeepsEarlierOnesForTheRest()
    {
        await FinishedAsync("since-abandoned", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"}""");
        await UnfinishedAsync(
            "since-abandoned", results: /*lang=json,strict*/ """{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","answer":"ok","answeredAt":"2026-01-02T00:05:00Z"}""", day: "02");

        await RunAsync(Reports("since-abandoned"), NewRun(scope: SinceLast, menu: "1\na") + "\n\nq");

        output.Should().Contain("Scope?   1 Home\nAreas (numbers", "the areas offered count the run just abandoned")
            .And.NotContain("== Session").And.Contain("[Home 1/2 · run 1/2] home.a").And.Contain("[Home 2/2 · run 2/2] home.b");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"api":null,"worker":{"image":"worker:edge"}}""", "API isn't")]
    [InlineData(/*lang=json,strict*/ """{"api":{"image":"api:edge"},"worker":null}""", "Worker isn't")]
    [InlineData(/*lang=json,strict*/ """{"api":null,"worker":null}""", "API and Worker aren't")]
    [InlineData("null", "API and Worker aren't")]
    public async Task AStoppedTestbed_StopsTheRun_BeforeThePull(string build, string said)
    {
        testbed.Build = build;

        (await RunAsync(Reports("stopped"), NewRun())).Should().Be(1);

        output.Should().EndWith($"Device? hands-on: the testbed's {said} running: run scripts/testbed.sh first (a branch run with its DEVICE_API_IMAGE)\n");
        testbed.Calls.Should().Equal("status");
        Directory.Exists(Reports("stopped")).Should().BeFalse("a stop before the first check leaves no report");
    }

    [Fact]
    public async Task AStoppedTestbed_StopsAResume_AndLeavesTheReport()
    {
        var reports = Reports("resume-stopped");
        await RunAsync(reports, NewRun() + "q");
        var before = Report(Path.Combine(reports, "phone")).ToJsonString();
        testbed.Build = /*lang=json,strict*/ """{"api":null,"worker":null}""";

        (await RunAsync(reports, Resume())).Should().Be(1);

        output.Should().Contain("the testbed's API and Worker aren't running").And.NotContain("another build");
        Report(Path.Combine(reports, "phone")).ToJsonString().Should().Be(before);
    }

    [Fact]
    public async Task AWorkerGoneAfterTheReload_StopsTheRun()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":null}""";

        (await RunAsync(Reports("reload-stopped"), NewRun(preflight: "\n" + NoBaseline))).Should().Be(1);

        testbed.Calls.Should().Equal("status", "pull", "reload", "status");
        output.Should().Contain("the testbed's Worker isn't running");
    }

    [Fact]
    public async Task ANewRun_OpensThePhonesWayIn_BeforeTheScope()
    {
        await RunAsync(Reports("phone-new"), NewRun() + "q");

        testbed.Calls.Should().Equal("status", "pull", "status", "phone");
        git.Calls.Should().BeEmpty("with no revision to compare, git is asked nothing");
        output.Should().Contain("  $ scripts/testbed.sh phone\n  1 blocking checks only").And.NotContain("fast mode");
    }

    [Fact]
    public async Task AResume_OpensThePhonesWayIn_BeforeItsFirstCheck()
    {
        await RunAsync(Reports("phone-resume"), NewRun() + "q");

        await RunAsync(Reports("phone-resume"), Resume() + "q");

        testbed.Calls.Should().Equal("status", "phone");
        output.Should().Contain("  $ scripts/testbed.sh phone\n\n== Session");
    }

    [Fact]
    public async Task APhonesWayInThatFails_StopsTheRun()
    {
        testbed.Failing.Add("phone");

        (await RunAsync(Reports("phone-fails"), NewRun())).Should().Be(1);

        output.Should().EndWith("phone failed\nhands-on: the testbed's URL can't be opened\n");
        Directory.Exists(Reports("phone-fails")).Should().BeFalse();
    }

    [Fact]
    public async Task KnobsLeftOn_AreNamed_AndEnterClearsThem()
    {
        testbed.Fast = true;

        await RunAsync(Reports("knobs-new"), NewRun(preflight: NoBaseline + "\n") + "q");

        output.Should().Contain("The testbed is still in fast mode: JWT__ACCESSTOKENMINUTES=1\nEnter scripts/testbed.sh normal  s keep fast mode> \n  $ scripts/testbed.sh normal\n  $ scripts/testbed.sh phone\n");
        testbed.Fast.Should().BeFalse();
    }

    [Fact]
    public async Task KnobsLeftOn_AreAllNamed_AndSKeepsThem_OnAResumeToo()
    {
        await RunAsync(Reports("knobs-resume"), NewRun() + "q");
        testbed.Fast = true;
        testbed.Knobs["Worker__WorkLeaseSeconds"] = "15";

        await RunAsync(Reports("knobs-resume"), Resume() + "sq");

        output.Should().Contain("fast mode: JWT__ACCESSTOKENMINUTES=1, Worker__WorkLeaseSeconds=15\n").And.Contain("keep fast mode> s\n  $ scripts/testbed.sh phone\n");
        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ATerminalsEnter_IsTakenAsEnter()
    {
        await RunAsync(Reports("terminal-enter"), NewRun() + "\rq");

        output.Should().Contain("Enter start  s skip area  q stop> \n").And.Contain("] session.a ");
    }

    [Fact]
    public async Task AnAreaWalkedToItsEnd_IsDoneBeforeItsReset()
    {
        var phone = Path.Combine(Reports("done-first"), "phone");
        var done = "";
        testbed.OnRun = command => done = command == "normal" ? $"{Report(phone)["areasDone"]?.ToJsonString()}" : done;

        await RunAsync(Reports("done-first"), NewRun() + "\nr\n\n\nq");

        done.Should().Be("""["session"]""", "a reset that is stopped or fails leaves the area done");
    }

    [Fact]
    public async Task ASignalAtAResumesPreflight_SaysHowToResume()
    {
        var file = await UnfinishedAsync("resume-signal");
        testbed.Fast = true;
        using var stop = new CancellationTokenSource();

        (await RunSignalledAsync(Reports("resume-signal"), null, stop.Token, Resume(), (Action)stop.Cancel, "s")).Should().Be(Dispatched.SignalCode);

        output.Should().Contain($"s keep fast mode> \nRun scripts/hands-on.sh again to resume {file}.\n");
    }

    [Fact]
    public async Task KnobsThatCannotBeCleared_StopTheRun()
    {
        testbed.Fast = true;
        testbed.Failing.Add("normal");

        (await RunAsync(Reports("knobs-fail"), NewRun(preflight: NoBaseline + "\n"))).Should().Be(1);

        output.Should().EndWith("normal failed\nhands-on: fast mode could not be ended\n");
        testbed.Calls.Should().NotContain("phone");
        Directory.Exists(Reports("knobs-fail")).Should().BeFalse();
    }

    [Fact]
    public async Task EachResult_RecordsTheBuildItWasAnsweredOn_AndTheReportItsFirst()
    {
        var reports = Reports("builds");
        await RunAsync(reports, NewRun() + "\nr\nq");
        testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(reports, Resume() + "\n\nq");
        await RunAsync(reports, Resume() + "\ns");

        var doc = Report(Path.Combine(reports, "phone"));
        string.Join(',', doc["results"]!.AsArray().Select(r => $"{r!["id"]} {r["build"]!["api"]!["revision"]}"))
            .Should().Be("session.a abc,session.b later,home.a later,home.b later", "a skipped area's results record it too");
        ((string)doc["build"]!["api"]!["revision"]!).Should().Be("abc");
    }

    [Fact]
    public async Task ANewRun_OffersTheBaseline_AndEnterRunsIt()
    {
        await RunAsync(Reports("baseline"), NewRun(preflight: "\n") + "q");

        testbed.Changes.Should().Be("baseline");
        output.Should().Contain("Pulling the latest build:\nEnter baseline  s skip> \n  $ scripts/testbed.sh baseline\n  $ scripts/testbed.sh phone\n  1 blocking checks only");
    }

    [Fact]
    public async Task AFailedBaseline_IsOfferedAgain()
    {
        testbed.Failing.Add("baseline");

        testbed.OnRun = _ =>
        {
            if (testbed.Changes == "baseline,baseline")
                testbed.Failing.Clear();
        };

        await RunAsync(Reports("baseline-again"), NewRun(preflight: "\n\n") + "q");

        testbed.Changes.Should().Be("baseline,baseline");
        output.Should().Contain("baseline failed\n  the baseline failed\nEnter baseline  s skip> ");
    }

    [Fact]
    public async Task AFailedBaseline_CanBeSkipped()
    {
        testbed.Failing.Add("baseline");

        await RunAsync(Reports("baseline-skip"), NewRun(preflight: "\n" + NoBaseline) + "q");

        testbed.Changes.Should().Be("baseline");
        output.Should().Contain("Scope? ");
    }

    [Fact]
    public async Task AResumedRun_OffersNoBaseline()
    {
        await RunAsync(Reports("baseline-resume"), NewRun() + "q");
        await RunAsync(Reports("baseline-resume"), Resume() + "q");

        output.Should().Contain("Resuming ").And.NotContain("Enter baseline");
    }

    [Fact]
    public async Task ANewerBuild_IsOffered_AndEnterReloadsOntoIt()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("newer"), NewRun(preflight: "\n" + NoBaseline) + "q");

        output.Should().Contain("A newer build arrived:\n  api: abc running, new pulled\nEnter reload  s keep current> \n  $ scripts/testbed.sh reload\nEnter baseline  s skip> s\n  $ scripts/testbed.sh phone\n  1 blocking checks only");
        testbed.Changes.Should().Be("reload");
        ((string)Report(Path.Combine(Reports("newer"), "phone"))["build"]!["api"]!["revision"]!).Should().Be("new");
    }

    [Fact]
    public async Task S_KeepsTheRunningBuild()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("keep"), NewRun(preflight: "s" + NoBaseline) + "q");

        testbed.Changes.Should().BeEmpty();
        ((string)Report(Path.Combine(Reports("keep"), "phone"))["build"]!["api"]!["revision"]!).Should().Be("abc");
    }

    [Fact]
    public async Task AFailedReload_StopsTheRun()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";
        testbed.Failing.Add("reload");

        (await RunAsync(Reports("reload-fails"), NewRun(preflight: "\n"))).Should().Be(1);

        output.Should().Contain("hands-on: the reload failed");
    }

    [Fact]
    public async Task AnApiThePullLeftOut_IsNotCompared()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":null,"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("pr-build"), NewRun() + "q");

        output.Should().NotContain("Enter reload");
    }

    [Fact]
    public async Task AFailedPull_IsSaid_AndTheRunGoesOn()
    {
        testbed.Failing.Add("pull");

        await RunAsync(Reports("offline"), NewRun() + "q");

        output.Should().Contain("The latest build couldn't be checked; going on with the running one.");
        ((string)Report(Path.Combine(Reports("offline"), "phone"))["scope"]!).Should().Be("all");
    }

    [Theory]
    [InlineData(2, "edge is 2 commits behind origin/master; CI may still be publishing.")]
    [InlineData(1, "edge is 1 commit behind origin/master; CI may still be publishing.")]
    public async Task EdgeBehindMaster_IsSaid(int commits, string said)
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        git.Behind = commits;

        await RunAsync(Reports("behind"), NewRun() + "q");

        output.Should().Contain(said);
        git.Calls.Should().Equal("fetch", "behind w1");
    }

    [Fact]
    public async Task EdgeLevelWithMaster_SaysNothing()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";

        await RunAsync(Reports("level"), NewRun() + "q");

        output.Should().NotContain("behind origin/master");
    }

    [Fact]
    public async Task AGitFailure_SaysNothing_AndTheRunGoesOn()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        git.Behind = 2;
        git.FetchFails = true;

        (await RunAsync(Reports("no-git"), NewRun() + "q")).Should().Be(0);

        output.Should().NotContain("behind origin/master");
        git.Calls.Should().Equal("fetch");
    }

    [Fact]
    public async Task AFailedCount_SaysNothing()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        var reports = Reports("no-count");
        git.Behind = null;

        await RunAsync(reports, NewRun() + "q");

        output.Should().NotContain("behind");
    }

    [Fact]
    public async Task SAtTheIntro_RecordsEachAskableCheckAsAnAreaSkip()
    {
        (await RunAsync(Reports("skip-area"), NewRun() + "s\n\n\n\n")).Should().Be(0);

        var session = Report(Path.Combine(Reports("skip-area"), "phone"))["results"]!.AsArray().Where(r => (string)r!["area"]! == "session").ToList();
        string.Join(',', session.Select(r => Without(r, "knobs", "build", "answeredAt"))).Should().Be(
            """{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","blocking":true,"refs":["#1"],"answer":"skip","reason":"area skipped"},{"id":"session.b","area":"session","do":"Do B.","see":"Check B.","blocking":false,"refs":[],"answer":"skip","reason":"area skipped"}""");
        session.Should().OnlyContain(r => r!["knobs"] != null && r["answeredAt"] != null && r["shownAt"] == null && r["log"] == null);
        testbed.Changes.Should().BeEmpty("a skipped area runs neither its setup nor its reset");
        output.Should().NotContain("Tap around: Sign in and out.").And.Contain("[Home 1/2 · run 3/4] home.a");
    }

    [Fact]
    public async Task QAtTheIntro_Stops_WithNothingToReset()
    {
        (await RunAsync(Reports("intro-q"), NewRun() + "q")).Should().Be(0);

        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ARunStoppedAfterAnAreaSkip_ResumesWithoutAskingThatArea()
    {
        await RunAsync(Reports("skip-resume"), NewRun() + "sq");
        await RunAsync(Reports("skip-resume"), Resume() + "\n\n\n\n");

        output.Should().NotContain("== Session");
        Answers(Report(Path.Combine(Reports("skip-resume"), "phone"))).Should().Be("session.a skip,session.b skip,home.a ok,home.b ok");
    }

    [Fact]
    public async Task AKeyDuringTheCountdown_Answers()
    {
        await RunAsync(Reports("timer"), NewRun() + "\nr\nt\n\nq");

        Answers(Report(Path.Combine(Reports("timer"), "phone"))).Should().Be("session.a ok,session.b ok");
        output.Should().Contain("\r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ");
    }

    [Fact]
    public async Task TDuringTheCountdown_RestartsIt_AndOtherKeysAreIgnored()
    {
        await RunAsync(Reports("timer-t"), NewRun() + $"\nr\nt{Tick}xt{Tick}q");

        output.Should().Contain("3s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  2s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  2s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ");
    }

    [Fact]
    public async Task UDuringTheCountdown_TakesBackThePreviousAnswer()
    {
        await RunAsync(Reports("timer-u"), NewRun() + "\nr\ntur\n\n\nq");

        Answers(Report(Path.Combine(Reports("timer-u"), "phone"))).Should().Be("session.a ok,session.b ok");
        testbed.Changes.Should().Be("fast,expire-session mira,expire-session mira,normal,unlock", "the undone check is asked again from its first step");
    }

    [Fact]
    public async Task InputEndingDuringTheCountdown_StopsTheRun()
    {
        (await RunAsync(Reports("timer-eof"), NewRun() + "\nr\nt")).Should().Be(0);

        output.Should().Contain("Stopped. Run scripts/hands-on.sh again");
    }

    [Fact]
    public async Task TheCountdown_CountsToItsEnd_ThenRingsAndPromptsAgain()
    {
        await RunAsync(Reports("countdown"), NewRun() + $"\nr\nt{Tick}{Tick}{Tick}\nq");

        output.Should().Contain("  1s left> \r\u001b[K\aEnter ok  i issue  s skip  n note  t timer  u undo  q stop> \n");
        Answers(Report(Path.Combine(Reports("countdown"), "phone"))).Should().Be("session.a ok,session.b ok");
    }

    [Fact]
    public async Task ATickAtAPlainPrompt_IsNoKey()
    {
        await RunAsync(Reports("tick-plain"), NewRun() + $"{Tick}\nr\n{Tick}\nq");

        Answers(Report(Path.Combine(Reports("tick-plain"), "phone"))).Should().Be("session.a ok,session.b ok");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1s")]
    [InlineData(".")]
    public async Task ATickThatIsNoPositiveNumber_IsRefused(string tick)
    {
        (await RunSignalledAsync(Reports("tick"), tick, CancellationToken.None)).Should().Be(1);

        output.Should().Be($"hands-on: HANDS_ON_TICK is not a number of seconds above 0: {tick}\n");
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData(".5")]
    [InlineData("2")]
    public async Task ATickOfAPositiveNumber_IsTaken(string tick)
    {
        (await RunSignalledAsync(Reports("tick-ok"), tick, CancellationToken.None)).Should().Be(0);

        output.Should().EndWith("Device? \nStopped.\n");
    }

    [Fact]
    public async Task Images_AreMovedBesideTheReport_NumberedWithTheirOwnExtensions()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(Path.Combine(drop, "with space"));
        foreach (var file in new[] { "with space/shot one.PNG", "b.HEIC", "noext", "note.png" })
            await File.WriteAllTextAsync(Path.Combine(drop, file), "", TestContext.Current.CancellationToken);
        var e = drop.Replace(" ", "\\ ", StringComparison.Ordinal);

        await RunAsync(
            Reports("images"),
            NewRun() + "\nriseen\nexpected\n" + $"{e}/with\\ space/shot\\ one.PNG {e}/b.HEIC\n{e}/missing.png {e}/noext\n{e}/noext\n\nnmine\n{e}/note.png\n\nq");

        var phone = Path.Combine(Reports("images"), "phone");
        var doc = Report(phone);
        var stem = Stem(phone);
        doc["results"]!.AsArray().Single(r => (string)r!["id"]! == "session.a")!["images"]!.ToJsonString()
            .Should().Be($"[\"{stem}/session.a-1.PNG\",\"{stem}/session.a-2.HEIC\",\"{stem}/session.a-3\"]");
        doc["results"]!.AsArray().Single(r => (string)r!["id"]! == "session.b")!["images"]!.ToJsonString().Should().Be($"[\"{stem}/session.b-1.png\"]");
        Directory.GetFiles(Path.Combine(phone, stem)).Select(Path.GetFileName).Where(f => !f!.EndsWith(".log", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            .Should().Equal("session.a-1.PNG", "session.a-2.HEIC", "session.a-3", "session.b-1.png");
        Directory.GetFiles(drop, "*", SearchOption.AllDirectories).Should().BeEmpty();
        output.Should().Contain($"nothing on that line taken: '{drop}/missing.png'\n");
    }

    [Fact]
    public async Task AnImageUnderTheHomeFolder_IsTakenByItsTilde()
    {
        var home = Path.Combine(root, "home");
        Directory.CreateDirectory(home);
        await File.WriteAllTextAsync(Path.Combine(home, "shot.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-home"), NewRun() + "\nrnx\n~/shot.png\n\nq");

        var phone = Path.Combine(Reports("images-home"), "phone");
        File.Exists(Path.Combine(phone, Stem(phone), "session.a-1.png")).Should().BeTrue();
        Directory.GetFiles(home).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Screenshot 2026-12-27 at 12.07.29\u202fPM.heic", "", "")]
    [InlineData("it's one.heic", " \t", "\t ")]
    public async Task APathDraggedInWithoutEscapes_IsTakenWhole(string file, string before, string after)
    {
        var drop = Path.Combine(root, "plain drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, file), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-plain"), NewRun() + $"\nrnx\n{before}{drop}/{file}{after}\n\nq");

        var phone = Path.Combine(Reports("images-plain"), "phone");
        File.Exists(Path.Combine(phone, Stem(phone), "session.a-1.heic")).Should().BeTrue();
        Directory.GetFiles(drop).Should().BeEmpty();
    }

    [Fact]
    public async Task AMissingPathWithSpaces_IsRefused_NamingEachPieceItWasReadAs()
    {
        await RunAsync(Reports("images-pieces"), NewRun() + "\nrnx\n/no/shot one.png\n\nq");

        output.Should().Contain("nothing on that line taken: '/no/shot' 'one.png'\n");
    }

    [Fact]
    public async Task AFileGivenTwice_IsRefused_OnOneLineOrAcrossLines_AndTakenOnce()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "twice.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-twice"), NewRun() + $"\nrnx\n{drop}/twice.png {drop}/twice.png\n{drop}/twice.png\n{drop}/twice.png\n\nq");

        Report(Path.Combine(Reports("images-twice"), "phone"))["results"]![0]!["images"]!.AsArray().Select(i => ((string)i!).Split('/')[1])
            .Should().Equal("session.a-1.png");
        output.Should().Contain($"or given twice; nothing on that line taken: '{drop}/twice.png'\n");
    }

    [Fact]
    public async Task InputEndingAtTheImagePrompt_RecordsNothing_AndMovesNoImage()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "kept.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-q"), NewRun() + $"\nrnhalf\n{drop}/kept.png\n");

        Answers(Report(Path.Combine(Reports("images-q"), "phone"))).Should().BeEmpty();
        File.Exists(Path.Combine(drop, "kept.png")).Should().BeTrue();
    }

    [Fact]
    public async Task AFailedCommand_SaysSoAndOffersRAgain()
    {
        testbed.Failing.Add("expire-session");

        await RunAsync(Reports("command-fails"), NewRun() + "\nrrs\nq");

        output.Should().Contain("expire-session failed\n  the command failed; r to try again\nr run  s skip  q stop> r");
        Answers(Report(Path.Combine(Reports("command-fails"), "phone"))).Should().Be("session.a skip");
        Read(Directory.GetFiles(Path.Combine(Reports("command-fails"), "phone"), "session.a.log", SearchOption.AllDirectories).Single())
            .Should().StartWith("$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task AnAnswer_IsRecordedWhenTheTestbedsLogsCannotBeRead()
    {
        testbed.Failing.Add("logs");

        await RunAsync(Reports("no-logs"), NewRun() + "\nrnseen\n\nq");

        var phone = Path.Combine(Reports("no-logs"), "phone");
        Answers(Report(phone)).Should().Be("session.a note");
        Read(Path.Combine(phone, Stem(phone), "session.a.log")).Should().EndWith("logs failed\n(the testbed's logs could not be read)\n");
    }

    [Fact]
    public async Task U_TakesBackAnswers_AnythingElseIncluded_AndAsksAgain()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "typo.png"), "", TestContext.Current.CancellationToken);

        (await RunAsync(Reports("undo"), NewRun() + $"\nr\nntypo\n{drop}/typo.png\n\nnx\n\nuuur\n\n\nq")).Should().Be(0);

        var phone = Path.Combine(Reports("undo"), "phone");
        Answers(Report(phone)).Should().Be("session.a ok,session.b ok");
        File.Exists(Path.Combine(drop, "typo.png")).Should().BeTrue("undoing an answer moves its images back");
        output.Should().NotContain("stays at");
        Directory.GetFileSystemEntries(Path.Combine(phone, Stem(phone))).Select(Path.GetFileName)
            .Should().Equal(["session.a.log"], "the undone answers' logs are deleted, and only the ok to the command's check keeps one");
        testbed.Changes.Should().Be("fast,expire-session mira,expire-session mira,normal,unlock");
        output.Should().Contain("Enter ok  i issue  s skip  n note  t timer  u undo  q stop")
            .And.Contain("Anything else? i issue  n note  u undo  Enter done  q stop")
            .And.Contain("took back session.anything-else: note")
            .And.Contain("took back session.b: note")
            .And.Contain("took back session.a: ok");
        output[output.IndexOf("took back session.a", StringComparison.Ordinal)..].Should().Contain("[Session 1/2 · run 1/4] session.a");
    }

    private async Task<string> DroppedAsync(string name)
    {
        var file = Path.Combine(root, "drop's", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "", TestContext.Current.CancellationToken);
        return file;
    }

    [Fact]
    public async Task Esc_LeavesANote_ForAnIssue_WithItsText()
    {
        await RunAsync(Reports("esc"), NewRun() + $"\nrntorn{Esc}i edge\nwhole\n\nq");

        var result = NewReport("esc")["results"]![0]!;
        result["answer"]!.GetValue<string>().Should().Be("issue");
        result["seen"]!.GetValue<string>().Should().Be("torn edge");
        result["expected"]!.GetValue<string>().Should().Be("whole");
        result["note"].Should().BeNull();
        output.Should().Contain("n\n  Esc goes back; what you typed stays\nNote: ");
        output.Should().Contain("Note: Enter ok  i issue", "Esc in the first line asks for the answer again, the command not run again");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task Esc_GoesBackALine_WithTheTextAndImagesOfTheLinesAfterIt()
    {
        var (first, second) = (await DroppedAsync("a b.png"), await DroppedAsync("c.png"));

        await RunAsync(Reports("esc-line"), NewRun() + $"\nriseen\nwant\n{first}\n\"{second}\"{Esc}{Esc}!\ned\n\n\nq");

        var result = NewReport("esc-line")["results"]![0]!;
        result["seen"]!.GetValue<string>().Should().Be("seen!");
        result["expected"]!.GetValue<string>().Should().Be("wanted");
        result["images"]!.AsArray().Should().HaveCount(2);
        File.Exists(first).Should().BeFalse("the image moved beside the report");
    }

    [Fact]
    public async Task Esc_FromTheImages_LetsOneBeDropped()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("esc-image"), NewRun() + $"\nrnx\n{file}\n{Esc}\n{Clear}\nq");

        NewReport("esc-image")["results"]![0]!["images"].Should().BeNull();
        File.Exists(file).Should().BeTrue();
    }

    [Fact]
    public async Task Esc_LeavesASkip_BeforeTheCommandRan_AndKeepsItsReason()
    {
        await RunAsync(Reports("esc-skip"), NewRun() + $"\nslat{Esc}se\nq");

        output.Should().Contain("Why (optional)? r run  s skip  q stop>");
        NewReport("esc-skip")["results"]![0]!["reason"]!.GetValue<string>().Should().Be("late");
        testbed.Changes.Should().Be("fast,normal,unlock");
    }

    [Fact]
    public async Task Esc_LeavesAnAnythingElseNote_ForItsChoice_AndTheNextOneStartsEmpty()
    {
        await RunAsync(Reports("esc-else"), NewRun() + $"\nr\n\nnon{Esc}ne\n\nntwo\n\nq");

        NewReport("esc-else")["results"]!.AsArray().Select(result => (string?)result!["note"]).OfType<string>().Should().Equal("one", "two");
    }

    [Fact]
    public async Task Esc_KeepsAFileWhosePathHasBlanks_AndARejectedLineLosesNoneGivenBefore()
    {
        var (first, second) = (await DroppedAsync("a.png"), await DroppedAsync("b c.png"));

        await RunAsync(Reports("esc-kept"), NewRun() + $"\nrnx\n\"{first}\"\n{second}{Esc}\n /missing.png\n\n\nq");

        output.Should().Contain("nothing on that line taken: '/missing.png'");
        NewReport("esc-kept")["results"]![0]!["images"]!.AsArray().Should().HaveCount(2);
        File.Exists(first).Should().BeFalse();
        File.Exists(second).Should().BeFalse();
    }

    [Fact]
    public async Task ANoteLeftWithEsc_IsThereAfterTheCheckBeforeIsTakenBackAndAnswered()
    {
        await RunAsync(Reports("esc-undo"), NewRun() + $"\nr\nnto{Esc}ur\nnrn\n\nq");

        Answers(NewReport("esc-undo")).Should().Be("session.a ok,session.b note");
        NewReport("esc-undo")["results"]!.AsArray().Select(result => (string?)result!["note"]).Should().Contain("torn");
    }

    [Fact]
    public async Task U_BringsBackEachAnythingElseNote()
    {
        await RunAsync(Reports("undo-else"), NewRun() + "\nr\n\nnone\n\nntwo\n\nuun\n\nn\n\n\nq");

        NewReport("undo-else")["results"]!.AsArray().Select(result => (string?)result!["note"]).OfType<string>().Should().Equal("one", "two");
    }

    [Fact]
    public async Task U_BringsBackAnIssuesTextAndImages()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("undo-text"), NewRun() + $"\nriseen\nwant\n{file}\n\nuri!\ned\n\n\nq");

        var result = NewReport("undo-text")["results"]!.AsArray().Should().ContainSingle().Which!;
        result["seen"]!.GetValue<string>().Should().Be("seen!");
        result["expected"]!.GetValue<string>().Should().Be("wanted");
        result["images"]!.AsArray().Should().ContainSingle();
        File.Exists(file).Should().BeFalse();
    }

    [Theory]
    [InlineData("no", "note", "no", "note")]
    [InlineData("so", "reason", "so", "soon")]
    public async Task U_BringsBackANote_OrASkipsReason(string answer, string field, string first, string second)
    {
        var key = answer[0];
        var end = key == 'n' ? "\n\n" : "\n";

        await RunAsync(Reports("undo-line"), NewRun() + $"\nr{key}{first}{end}ur{key}{second[first.Length..]}{end}q");

        NewReport("undo-line")["results"]!.AsArray().Should().ContainSingle().Which![field]!.GetValue<string>().Should().Be(second);
    }

    [Fact]
    public async Task U_OfAnOk_LeavesEveryLineEmpty()
    {
        await RunAsync(Reports("undo-ok"), NewRun() + "\nr\nuriseen\nwant\n\nuri\n\n\n\nq");
        await RunAsync(Reports("undo-ok-skip"), NewRun() + "\nr\nurslate\nq");

        var issue = NewReport("undo-ok")["results"]![0]!;
        issue["seen"]!.GetValue<string>().Should().Be("seen");
        issue["expected"]!.GetValue<string>().Should().Be("want");
        NewReport("undo-ok-skip")["results"]![0]!["reason"]!.GetValue<string>().Should().Be("late");
    }

    [Fact]
    public async Task AnAnswer_DropsTheTextTypedForAnotherKind()
    {
        await RunAsync(Reports("drop-text"), NewRun() + $"\nrnold{Esc}\nurnnew\n\nq");

        NewReport("drop-text")["results"]![0]!["note"]!.GetValue<string>().Should().Be("new");
    }

    [Fact]
    public async Task U_BringsBackNoImageThatStaysWhereItIs()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("undo-taken"), [NewRun() + $"\nrnx\n{file}\n\n", () => File.WriteAllText(file, "new"), "urn\n\nq"]);

        output.Should().Contain($"  {file} stays at ");
        NewReport("undo-taken")["results"]![0]!["images"].Should().BeNull();
    }

    [Fact]
    public async Task U_IsOfferedAtACommandChecksFirstStepToo()
    {
        Variant(c => c.StepsOf("session")[1]!["command"] = new JsonArray("unlock"));

        await RunAsync(Reports("undo-command"), NewRun() + "\nr\nu");

        output.Should().Contain("r runs: scripts/testbed.sh unlock\n\n[Session 2/2 · run 2/4] session.b\nSee: Check B.\nr run  s skip  u undo  q stop> u\n  took back session.a: ok");
    }

    [Fact]
    public async Task U_DoesNothingWhereThereIsNothingToTakeBack()
    {
        await RunAsync(Reports("undo-start"), NewRun() + "\nuer\n\n\n\nut\nq");

        Answers(Report(Path.Combine(Reports("undo-start"), "phone"))).Should().Be("session.a ok,session.b ok,home.a ok");
        output.Should().Contain("[Session 1/2 · run 1/4] session.a  (blocking)\nSee: Check A.\nrefs: #1\nr run  s skip  q stop>")
            .And.Contain("[Home 1/2 · run 3/4] home.a\nSee: Home A.\nrefs: #2 #3\nEnter ok  i issue  s skip  n note  q stop>")
            .And.NotContain("\a", "t starts no timer at a check without a wait");
    }

    [Fact]
    public async Task BlockingIssues_ComeFirstInTheReport()
    {
        Variant(c => c.CheckOf("home", 0)["blocking"] = true);

        await RunAsync(Reports("order"), NewRun() + "\nr\niX\nY\n\n\n\niX\nY\n\n\n\n");

        Answers(Report(Path.Combine(Reports("order"), "phone"))).Should().Be("home.a issue,session.b issue,session.a ok,home.b ok");
    }

    [Fact]
    public async Task AnAnythingElseLog_HoldsNoEarlierChecksCommand()
    {
        Variant(c => c.StepsOf("session")[1]!["command"] = new JsonArray("unlock"));

        await RunAsync(Reports("else-log"), NewRun() + "\nr\nr\nnlater\n\nq");

        var phone = Path.Combine(Reports("else-log"), "phone");
        Read(Path.Combine(phone, Stem(phone), "session.anything-else-1.log")).Should().StartWith("$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheResumedAreasAnswers_AndAsksAgain()
    {
        await RunAsync(Reports("undo-resume"), NewRun() + "\nr\nq");
        await RunAsync(Reports("undo-resume"), Resume() + "\nuq");

        Answers(Report(Path.Combine(Reports("undo-resume"), "phone"))).Should().BeEmpty();
        output.Should().Contain("[Session 2/2 · run 2/4] session.b\nSee: Check B.\nEnter ok  i issue  s skip  n note  t timer  u undo  q stop> u\n  took back session.a: ok\n")
            .And.Contain("[Session 1/2 · run 1/4] session.a");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLastAnswered_NotTheReportsFirst()
    {
        await RunAsync(Reports("undo-order"), NewRun() + "\nr\niX\nY\n\nq");
        await RunAsync(Reports("undo-order"), Resume() + "u");

        output.Should().Contain("took back session.b: issue\n  $ scripts/testbed.sh fast\n\nDo: Do B.\n\n[Session 2/2 · run 2/4] session.b", "an undo back into a check runs the setup first");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLaterCheck_OfAnswersGivenInOneSecond()
    {
        timeline.Clock.AutoAdvanceAmount = TimeSpan.Zero;
        await RunAsync(Reports("undo-tie"), NewRun() + "\nr\n\nq");
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        await RunAsync(Reports("undo-tie"), Resume() + "u");

        output.Should().Contain("took back session.b: ok");
    }

    [Fact]
    public async Task U_AfterAResume_LeavesAnEarlierSessionsImageBesideTheReport()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "shot.png"), "", TestContext.Current.CancellationToken);
        await RunAsync(Reports("undo-image"), NewRun() + $"\nrnx\n{drop}/shot.png\n\nq");

        await RunAsync(Reports("undo-image"), Resume() + "\nuq");

        var phone = Path.Combine(Reports("undo-image"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        File.Exists(Path.Combine(phone, Stem(phone), "session.a.log")).Should().BeFalse("its log is deleted");
        output.Should().Contain($"  {kept} stays beside the report\n  took back session.a: note");
    }

    [Fact]
    public async Task AnImageAddedAgainAfterAnUndo_TakesTheNextFreeNumber()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "shot.png"), "first", TestContext.Current.CancellationToken);
        await RunAsync(Reports("again"), NewRun() + $"\nrnx\n{drop}/shot.png\n\nq");
        await File.WriteAllTextAsync(Path.Combine(drop, "shot.png"), "second", TestContext.Current.CancellationToken);

        await RunAsync(Reports("again"), Resume() + $"\nu\nrnx\n{drop}/shot.png\n\nq");

        var phone = Path.Combine(Reports("again"), "phone");
        var folder = Path.Combine(phone, Stem(phone));
        (await File.ReadAllTextAsync(Path.Combine(folder, "session.a-1.png"), TestContext.Current.CancellationToken)).Should().Be("first");
        (await File.ReadAllTextAsync(Path.Combine(folder, "session.a-2.png"), TestContext.Current.CancellationToken)).Should().Be("second");
        Report(phone)["results"]!.AsArray().Single(r => (string)r!["id"]! == "session.a")!["images"]!.ToJsonString()
            .Should().Be($"[\"{Stem(phone)}/session.a-2.png\"]");
    }

    [Fact]
    public async Task U_AtACheckAddedAfterANote_TakesBackTheNote_AndStillAsksTheCheck()
    {
        await RunAsync(Reports("added-note"), NewRun() + "\nr\n\nnlater\n\nq");
        AddFirstCheck();

        await RunAsync(Reports("added-note"), Resume() + "\nu\n\nq");

        output.Should().Contain("  took back session.anything-else: note\n\n[Session 1/3 · run 1/5] session.new\n");
        var doc = Report(Path.Combine(Reports("added-note"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.b ok,session.new ok");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task U_AtACheckAddedBeforeAnsweredOnes_TakesBackTheLast_AndAsksBoth()
    {
        await RunAsync(Reports("added-undo"), NewRun() + "\nr\n\nq");
        AddFirstCheck();

        await RunAsync(Reports("added-undo"), Resume() + "\nu\n\n\nq");

        output.Should().Contain("  took back session.b: ok\n\n[Session 1/3 · run 1/5] session.new\n");
        var doc = Report(Path.Combine(Reports("added-undo"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.new ok,session.b ok");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task AStep_ShowsTheLinksOfTheCasesItAndItsChecksName_OnceEach()
    {
        Variant(c =>
        {
            c.StepsOf("home")[0]!["do"] = "Open the `burst` case's day.";
            c.CheckOf("home", 0)["see"] = "The `undated` case is not among `burst`.";
        });

        await RunAsync(Reports("links"), NewRun() + "\nr\n\n\n\nq");

        output.Should().Contain("\nDo: Open the `burst` case's day.\nlinks to burst undated\n\n[Home 1/2 · run 3/4] home.a\nSee: The `undated` case is not among `burst`.\nrefs: #2 #3\nEnter ok");
        testbed.Calls.Where(c => c.StartsWith("links", StringComparison.Ordinal)).Should().Equal("links burst undated");
    }

    [Fact]
    public async Task AStepWhoseLinksFail_SaysSo_AndItsCheckIsAsked()
    {
        testbed.Failing.Add("links");
        Variant(c => c.StepsOf("home")[0]!["do"] = "Open `burst`.");

        await RunAsync(Reports("links-fail"), NewRun() + "\nr\n\n\n\n\nq");

        output.Should().Contain("Do: Open `burst`.\nlinks failed\n\n[Home 1/2 · run 3/4] home.a\n");
        Answers(NewReport("links-fail")).Should().Be("session.a ok,session.b ok,home.a ok");
    }

    [Fact]
    public async Task ACheckAddedBeforeAnsweredOnes_IsAsked_AndTheAnsweredOnesAreNot()
    {
        await RunAsync(Reports("added"), NewRun() + "\nr\nq");
        AddFirstCheck();

        await RunAsync(Reports("added"), Resume() + "\n\nq");

        output.Should().Contain("[Session 1/3 · run 1/5] session.new").And.Contain("[Session 3/3 · run 3/5] session.b")
            .And.NotContain("] session.a");
    }

    [Fact]
    public async Task AnAreaWhoseAnythingElseEnded_IsNotAskedAgainOnResume()
    {
        await RunAsync(Reports("ended"), NewRun() + "\nr\n\n\nq");
        await RunAsync(Reports("ended"), Resume() + "\n\n\n\n");

        output.Should().NotContain("== Session").And.Contain("[Home 1/2 · run 3/4] home.a");
        var doc = Report(Path.Combine(Reports("ended"), "phone"));
        doc["areasDone"]!.ToJsonString().Should().Be("""["session","home"]""");
        Answers(doc).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok");
    }

    [Fact]
    public async Task APartlyAnsweredAreaSkippedOnResume_KeepsItsAnswers_AndIsNotAskedAgain()
    {
        await RunAsync(Reports("partly"), NewRun() + "\nr\nq");
        await RunAsync(Reports("partly"), Resume() + "sq");
        await RunAsync(Reports("partly"), Resume() + "q");

        output.Should().NotContain("== Session").And.Contain("== Home (area 2 of 2) ==");
        var doc = Report(Path.Combine(Reports("partly"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.b skip");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task ARunStoppedAtALaterAreasAnythingElse_AsksItAgainOnResume()
    {
        await RunAsync(Reports("else-home"), NewRun() + "\nr\n\n\n\n\n\nq");
        await RunAsync(Reports("else-home"), Resume());

        output.Should().NotContain("== Session").And.Contain("== Home ==\nTap around: Scroll.\nAnything else?");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLatestAnswer_EvenOfAnEarlierCheck()
    {
        await RunAsync(Reports("undo-latest"), NewRun() + "\nr\nq");
        AddFirstCheck();
        await RunAsync(Reports("undo-latest"), Resume() + "\n\nq");

        await RunAsync(Reports("undo-latest"), Resume() + "\nuq");

        output.Should().Contain("took back session.new: ok\n\nDo: Do new.\n\n[Session 1/3 · run 1/5] session.new");
    }

    [Fact]
    public async Task U_AtAResumedAnythingElse_TakesBackANoteFromBeforeTheResume()
    {
        await RunAsync(Reports("else-old-note"), NewRun() + "\nr\n\nnearly\n\nq");

        await RunAsync(Reports("else-old-note"), Resume() + "u\nq");

        Answers(Report(Path.Combine(Reports("else-old-note"), "phone"))).Should().Be("session.a ok,session.b ok");
        output.Should().Contain("took back session.anything-else: note\nAnything else? i issue  n note  u undo  Enter done  q stop> \n\n== Home (area 2 of 2) ==");
    }

    [Fact]
    public async Task AnAreaWhoseChecksAreGone_StillEndsItsAnythingElse_AndUndoesToNothing()
    {
        await RunAsync(Reports("gone"), NewRun() + "\nr\n\nq");
        Variant(c => c.Areas["session"]!["steps"] = new JsonArray());

        await RunAsync(Reports("gone"), Resume() + "uuse\nq");

        output.Should().Contain("took back session.a: ok\nAnything else? i issue  n note  Enter done  q stop> \n\n== Home (area 1 of 1) ==");
        Answers(Report(Path.Combine(Reports("gone"), "phone"))).Should().BeEmpty();
    }

    [Fact]
    public async Task ADoneAreaThatGainsACheck_IsNotOpenedAgain()
    {
        await RunAsync(Reports("done-gains"), NewRun() + "\nr\n\n\nq");
        Variant(c => c.StepsOf("session").Add(HandsOnFixture.Step("session.new")));

        await RunAsync(Reports("done-gains"), Resume() + "q");

        output.Should().NotContain("== Session").And.Contain("== Home (area 2 of 2) ==");
        Answers(Report(Path.Combine(Reports("done-gains"), "phone"))).Should().Be("session.a ok,session.b ok");
    }

    [Fact]
    public async Task AReportWithoutAreasDone_IsResumed_AndGainsThem()
    {
        var phone = Path.Combine(Reports("old"), "phone");
        await UnfinishedAsync("old", "blocking");

        (await RunAsync(Reports("old"), Resume() + "\nr\n\n\n\n\n")).Should().Be(0);

        Report(phone)["areasDone"]!.ToJsonString().Should().Be("""["session","home"]""");
    }

    [Fact]
    public async Task AResumedReport_KeepsTheFieldsAndGapsItCameWith()
    {
        const string old = /*lang=json,strict*/ """{"id":"session.a","area":"session","answer":"ok","later":{"kept":[1]}}""";
        await UnfinishedAsync("kept", results: old);

        await RunAsync(Reports("kept"), Resume() + "\n\nq");

        var results = Report(Path.Combine(Reports("kept"), "phone"))["results"]!.AsArray();
        results.Select(r => (string)r!["id"]!).Should().Equal("session.a", "session.b");
        results[0]!.ToJsonString().Should().Be(old, "a reader tells a result without a build from one whose build could not be read");
    }

    [Fact]
    public async Task AnImageWhosePlaceIsTakenAgain_StaysBesideTheReport_AndSaysWhere()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        var taken = Path.Combine(drop, "taken.png");
        await File.WriteAllTextAsync(taken, "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("undo-taken"), NewRun() + $"\nrnx\n{taken}\n\n", () => File.WriteAllText(taken, ""), "uq");

        var phone = Path.Combine(Reports("undo-taken"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        output.Should().Contain($"{taken} stays at {kept}\n");
    }

    [Fact]
    public async Task Q_StopsTheRun_RunningTheReset_AndAResumeContinuesTheReport()
    {
        var reports = Reports("resume");
        (await RunAsync(reports, NewRun() + "\nr\nq")).Should().Be(0);
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        var phone = Path.Combine(reports, "phone");
        var stopped = Report(phone);
        stopped["finished"].Should().BeNull();
        stopped["results"]!.AsArray().Should().HaveCount(1);
        output.Should().EndWith($"\nStopped. Run scripts/hands-on.sh again to resume {Directory.GetFiles(phone).Single()}.\n  $ scripts/testbed.sh normal\n  $ scripts/testbed.sh unlock\n");

        (await RunAsync(reports, Resume() + "\nsno time\n\n\n\n\n\n")).Should().Be(0);

        testbed.Changes.Should().Be("fast,normal,unlock", "the resumed run reruns the area's setup");
        output.Should().Contain("Resuming ").And.Contain("[Session 2/2 · run 2/4] session.b")
            .And.NotContain("The testbed runs another build");
        testbed.Calls.Should().NotContain("pull");
        var doc = Report(phone);
        $"{doc["scope"]} {doc["os"]} {Answers(doc)}".Should().Be("all iOS session.a ok,session.b skip,home.a ok,home.b ok");
        ((string)doc["results"]![1]!["reason"]!).Should().Be("no time");
        doc["finished"].Should().NotBeNull();
        output.Should().Contain("\nAnswers: 3 ok, 0 issue, 0 note, 1 skip\nBlocking issues: none\n", "the counts take in the answers given before the resume");
    }

    [Fact]
    public async Task TheEndOfARun_ListsEveryBlockingIssue_InTheReportsOrder()
    {
        await RunAsync(Reports("two-blocking"), NewRun() + "\nriseen A\nexpected A\n\n\n\n\n\niseen B\nexpected B\n\n\n");

        output.Should().Contain("\nAnswers: 2 ok, 2 issue, 0 note, 0 skip\nBlocking issues: session.a, home.b\n");
    }

    [Fact]
    public async Task AResumeOnAnotherBuild_SaysSo()
    {
        var reports = Reports("resume-build");
        await RunAsync(reports, NewRun() + "q");
        testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(reports, Resume() + "q");

        output.Should().Contain("The testbed runs another build than the report records: {\"api\":{\"image\":\"api:edge\",\"revision\":\"later\"},\"worker\":{\"image\":\"worker:edge\",\"revision\":null}}\n");
    }

    [Fact]
    public async Task ARunStoppedAtAnythingElse_AsksItAgainOnResume_WithoutTheSetup()
    {
        await RunAsync(Reports("else"), NewRun() + "\nr\n\nq");
        await RunAsync(Reports("else"), Resume() + "enlater\n\n\n\n\n\n\n");

        Answers(Report(Path.Combine(Reports("else"), "phone"))).Should().Be("session.a ok,session.b ok,session.anything-else note,home.a ok,home.b ok");
        testbed.Changes.Should().BeEmpty();
        output.Should().Contain("== Session ==\nTap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop> n\n", "other keys do nothing");
    }

    [Fact]
    public async Task EachAnythingElseNote_IsNumbered()
    {
        await RunAsync(Reports("else-twice"), NewRun() + "\nr\n\nnfirst\n\nnsecond\n\nq");

        var phone = Path.Combine(Reports("else-twice"), "phone");
        Directory.GetFiles(Path.Combine(phone, Stem(phone))).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Should().Equal("session.a.log", "session.anything-else-1.log", "session.anything-else-2.log");
    }

    [Fact]
    public async Task UAtAResumedAnythingElse_TakesBackItsNote()
    {
        await RunAsync(Reports("else-undo"), NewRun() + "\nr\n\nq");
        await RunAsync(Reports("else-undo"), Resume() + "nlater\n\nu\n\n\n\n\n");

        Answers(Report(Path.Combine(Reports("else-undo"), "phone"))).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok");
    }

    [Fact]
    public async Task InputEndingMidRun_StopsIt_AndRunsTheReset()
    {
        (await RunAsync(Reports("eof"), NewRun() + "\nr\n")).Should().Be(0);

        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFailedReset_TurnsTheExitNonZero_AndTheRestStillRuns()
    {
        testbed.Failing.Add("normal");

        (await RunAsync(Reports("failing"), NewRun() + "\nr\n\n\n\n\n\n\n")).Should().Be(1);

        output.Should().Contain("normal failed").And.Contain("hands-on: the reset [\"normal\"] failed");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFileFailure_EndsTheRunWithItsMessage_AndStillRunsTheReset()
    {
        var reports = Reports("vanishing");

        (await RunAsync(reports, NewRun() + "\nr\n", () => Directory.Delete(reports, recursive: true), "\n")).Should().Be(1);

        output.Should().MatchRegex(@"\nhands-on: Could not find a part of the path '[^']+'\.\n");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFailedSetup_IsSaid_AndRTriesItAgain()
    {
        testbed.Failing.Add("fast");

        (await RunAsync(Reports("setup-retry"), NewRun() + "\n", Works("fast"), "rq")).Should().Be(0);

        output.Should().Contain("fast failed\n  the setup [\"fast\"] failed\nr try again  s skip area  q stop> r\n  $ scripts/testbed.sh fast\n\nDo: Do A.\n");
        testbed.Changes.Should().Be("fast,fast,normal,unlock");
    }

    [Fact]
    public async Task SAfterAFailedSetup_ResetsFirst_ThenSkipsTheArea()
    {
        Variant(c => c.Areas["session"]!["setup"] = JsonNode.Parse("""[["fast"], ["due", "mira"]]"""));
        testbed.Failing.Add("due");

        (await RunAsync(Reports("setup-skip"), NewRun() + "\ns\n\n\n\n")).Should().Be(0);

        testbed.Changes.Should().Be("fast,due mira,normal,unlock");
        var doc = Report(Path.Combine(Reports("setup-skip"), "phone"));
        Answers(doc).Should().Be("session.a skip,session.b skip,home.a ok,home.b ok");
        doc["results"]!.AsArray().Where(r => (string)r!["area"]! == "session")
            .Should().OnlyContain(r => (string)r!["reason"]! == "area skipped" && r["knobs"]!.ToJsonString() == "{}", "the reset ran before the skip was recorded");
        output.Should().Contain("== Home (area 2 of 2) ==").And.Contain("[Home 1/2 · run 3/4] home.a");
    }

    [Fact]
    public async Task QAfterAFailedSetup_StopsTheRun_AndRunsItsReset()
    {
        testbed.Failing.Add("fast");

        (await RunAsync(Reports("setup-fails"), NewRun() + "\nq")).Should().Be(0);

        output.Should().Contain("r try again  s skip area  q stop> q\n\nStopped. Run scripts/hands-on.sh again to resume ");
        testbed.Changes.Should().Be("fast,normal,unlock");
    }

    [Fact]
    public async Task R_RunsACommandAgainAtTheAnswer_AndSaysWhenItFails()
    {
        (await RunAsync(Reports("again"), NewRun() + "\nrr", Fails("expire-session"), "r\nq")).Should().Be(0);

        testbed.Changes.Should().Be("fast,expire-session mira,expire-session mira,expire-session mira,normal,unlock");
        output.Should().Contain("Enter ok  i issue  s skip  n note  r run again  q stop> r\n  $ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\nEnter ok  i issue  s skip  n note  r run again  q stop> r\n  $ scripts/testbed.sh expire-session mira\nexpire-session failed\n  the command failed\nEnter ok  i issue  s skip  n note  r run again  q stop> \n");
        Answers(Report(Path.Combine(Reports("again"), "phone"))).Should().Be("session.a ok");
    }

    [Fact]
    public async Task ASignal_EndsTheRunWithItsCode_AfterTheReset()
    {
        using var stop = new CancellationTokenSource();
        testbed.OnRun = line =>
        {
            if (line == "fast")
                stop.Cancel();
        };

        (await RunSignalledAsync(Reports("interrupt"), null, stop.Token, NewRun() + "\n\n")).Should().Be(Dispatched.SignalCode);
        testbed.Changes.Should().Be("fast,normal,unlock");
        var phone = Path.Combine(Reports("interrupt"), "phone");
        output.Should().Contain($"\nRun scripts/hands-on.sh again to resume {Directory.GetFiles(phone).Single()}.\n  $ scripts/testbed.sh normal\n");
    }

    [Fact]
    public async Task ASignalBeforeAReport_GivesNoResumeHint()
    {
        using var stop = new CancellationTokenSource();

        (await RunSignalledAsync(Reports("early"), null, stop.Token, (Action)stop.Cancel, NewRun())).Should().Be(Dispatched.SignalCode);
        output.Should().NotContain("resume");
    }

    [Theory]
    [InlineData($"0\n9\nx\n{Phone}", All, "phone", "Phone")]
    [InlineData(Laptop, $"0\n4\n{All}", "laptop", "Laptop")]
    public async Task AWrongDeviceOrScope_IsAskedAgain(string device, string scope, string folder, string name)
    {
        await RunAsync(Reports("ask-again"), NewRun(device, scope) + "q");

        var report = Report(Path.Combine(Reports("ask-again"), folder));
        ((string)report["deviceName"]!).Should().Be(name);
        ((string)report["scope"]!).Should().Be("all");
        output.Should().StartWith("  1 Phone\n  2 Laptop\nDevice? ");
    }

    private static void SplitFirstStep(ChecklistFiles files)
    {
        var checks = files.StepsOf("session")[0]!["checks"]!.AsArray();
        checks.Add(JsonNode.Parse(/*lang=json,strict*/ """{ "id": "session.a2", "see": "Check A2.", "devices": ["phone"], "blocking": false }"""));
    }

    private static void AddConditions(ChecklistFiles files)
    {
        files.StepsOf("session").Add(HandsOnFixture.Step("session.dark", "Do dark.", "Night.", "dark"));
        files.StepsOf("home").Add(HandsOnFixture.Step("home.cut", "Do cut.", "Cut.", "reduce-motion"));
        files.StepsOf("home").Add(HandsOnFixture.Step("home.dark", "Do home dark.", "Night at home.", "dark"));
    }

    private const string FirstLegs = "\nr\n\n\n\n\n\n\n";

    [Fact]
    public async Task AStepWithSeveralChecks_IsShownAndRunOnce_AndEachCheckHasItsOwnAnswer()
    {
        Variant(SplitFirstStep);

        await RunAsync(Reports("split"), NewRun() + "\nr\niseen\nwant\n\nq");

        output.Split("Do: Do A.\n").Should().HaveCount(2);
        output.Should().Contain("[Session 1/3 · run 1/5] session.a  (blocking)\nSee: Check A.\n")
            .And.Contain("[Session 2/3 · run 2/5] session.a2\nSee: Check A2.\nEnter ok  i issue  s skip  n note  r run again  u undo  q stop> i");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        var phone = Path.Combine(Reports("split"), "phone");
        Answers(Report(phone)).Should().Be("session.a2 issue,session.a ok");
        foreach (var check in new[] { "session.a", "session.a2" })
            Read(Path.Combine(phone, Stem(phone), $"{check}.log")).Should().StartWith("$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\n$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task ASkipBeforeTheCommand_LeavesItToTheStepsNextCheck()
    {
        Variant(SplitFirstStep);

        await RunAsync(Reports("split-skip"), NewRun() + "\ns\nr\nq");

        output.Should().Contain("session.a2\nSee: Check A2.\nr run  s skip  u undo  q stop> r");
        Answers(NewReport("split-skip")).Should().Be("session.a skip,session.a2 ok");
    }

    [Fact]
    public async Task U_WithinAStep_AsksItsCheckAgain_WithoutTheStep()
    {
        Variant(SplitFirstStep);

        await RunAsync(Reports("split-undo"), NewRun() + "\nr\nu\n\nq");

        output.Split("Do: Do A.\n").Should().HaveCount(2);
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        Answers(NewReport("split-undo")).Should().Be("session.a ok,session.a2 ok");
    }

    [Fact]
    public async Task U_AtAnythingElse_ShowsTheLastStepAgain()
    {
        await RunAsync(Reports("else-step"), NewRun() + "\nr\n\nuq");

        output.Should().Contain("took back session.b: ok\n\nDo: Do B.\n\n[Session 2/2 · run 2/4] session.b");
    }

    [Fact]
    public async Task AStepsSetup_RunsBeforeItIsShown()
    {
        Variant(c => c.StepsOf("session")[1]!["setup"] = JsonNode.Parse("""[["due", "crawl"], ["delete"]]"""));

        await RunAsync(Reports("step-setup"), NewRun() + "\nr\nq");

        testbed.Changes.Should().Be("fast,expire-session mira,due crawl,delete,normal,unlock");
        output.Should().Contain("  $ scripts/testbed.sh due crawl\n  $ scripts/testbed.sh delete\n\nDo: Do B.\n");
    }

    [Fact]
    public async Task AStepsSetupGivenUp_SkipsTheRestOfTheArea_AfterItsReset()
    {
        Variant(c => c.StepsOf("session")[1]!["setup"] = JsonNode.Parse("""[["delete"]]"""));
        testbed.Failing.Add("delete");

        await RunAsync(Reports("step-setup-fails"), NewRun() + "\nr\nrsq");

        output.Should().Contain("  the setup [\"delete\"] failed\nr try again  s skip area  q stop> r\n").And.NotContain("Do: Do B.").And.Contain("== Home (area 2 of 2) ==");
        testbed.Changes.Should().Be("fast,expire-session mira,delete,delete,normal,unlock");
        var doc = NewReport("step-setup-fails");
        Answers(doc).Should().Be("session.a ok,session.b skip");
        doc["results"]![1]!["reason"]!.GetValue<string>().Should().Be("area skipped");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task ChecksThatNeedACondition_AreAskedInItsPass_AfterEveryArea()
    {
        Variant(AddConditions);

        (await RunAsync(Reports("passes"), NewRun() + FirstLegs + "\n\n\n\n\n\n\n\n")).Should().Be(0);

        output.Should().Contain("[Home 2/2 · run 4/7] home.b")
            .And.Contain("Enter done  q stop> \n\n== Reduce Motion ==\nTurn Reduce Motion on.\nEnter start  s skip pass  q stop> \n\n== Reduce Motion, Home (area 1 of 1) ==\nHome's cards.\nStart in: Signed in, on Home\n")
            .And.Contain("\nDo: Do cut.\n\n[Reduce Motion, Home 1/1 · run 5/7] home.cut\nSee: Cut.\nEnter ok  i issue  s skip  n note  q stop> \n\nTurn Reduce Motion off.\n\n== Dark appearance ==\nSet the device to dark.\n")
            .And.Contain("== Dark appearance, Session (area 1 of 2) ==").And.Contain("[Dark appearance, Home 1/1 · run 7/7] home.dark")
            .And.Contain("\n\nSet the device to light.\n\nReport: ");
        output.Split("Tap around:").Should().HaveCount(3, "a pass asks no Anything else?");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock,fast,normal,unlock", "an area is set up again in a pass");
        var doc = NewReport("passes");
        Answers(doc).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok,home.cut ok,session.dark ok,home.dark ok");
        Without(doc["results"]![4], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            /*lang=json,strict*/ """{"id":"home.cut","area":"home","do":"Do cut.","see":"Cut.","blocking":false,"refs":[],"answer":"ok","needs":"reduce-motion"}""");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session","home"]""");
    }

    [Fact]
    public async Task ASkippedPass_RecordsItsUnansweredChecks_AndIsNotOfferedAgain()
    {
        Variant(AddConditions);

        await RunAsync(Reports("pass-skip"), NewRun() + FirstLegs + "\n\n\nsq");

        output.Should().NotContain("== Dark appearance, Session").And.NotContain("Set the device to light.");
        var doc = NewReport("pass-skip");
        Answers(doc).Should().EndWith("home.cut ok,session.dark skip,home.dark skip");
        doc["results"]!.AsArray().TakeLast(2).Should().OnlyContain(r => (string)r!["reason"]! == "pass skipped" && (string)r["needs"]! == "dark" && r["shownAt"] == null);
        doc["finished"].Should().NotBeNull();
    }

    [Fact]
    public async Task AResumedRun_GoesOnInItsPass_AndPassesOverTheAnsweredOnes()
    {
        Variant(AddConditions);
        await RunAsync(Reports("pass-resume"), NewRun() + FirstLegs + "\n\n\n\n\n\nq");

        (await RunAsync(Reports("pass-resume"), Resume() + "\n\n\n")).Should().Be(0);

        output.Should().NotContain("== Session").And.NotContain("== Reduce Motion").And.NotContain("Dark appearance, Session")
            .And.Contain("== Dark appearance ==\nSet the device to dark.\n").And.Contain("== Dark appearance, Home (area 2 of 2) ==");
    }

    [Fact]
    public async Task AnAreaSkippedInAPass_SkipsOnlyItsChecksThere_AndIsNotDone()
    {
        Variant(AddConditions);
        await UnfinishedAsync("pass-area", results: """{"id":"session.a","answer":"ok"},{"id":"session.b","answer":"ok"},{"id":"home.a","answer":"ok"},{"id":"home.b","answer":"ok"},{"id":"home.cut","answer":"ok"}""");

        (await RunAsync(Reports("pass-area"), Resume() + "\ns\n\n")).Should().Be(0);

        var doc = Report(Path.Combine(Reports("pass-area"), "phone"));
        Answers(doc).Should().EndWith("session.dark skip,home.dark ok");
        doc["results"]![5]!["reason"]!.GetValue<string>().Should().Be("area skipped");
        doc["areasDone"].Should().BeNull();
        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAreaSkippedAtItsStart_IsStillAskedInAPass()
    {
        Variant(AddConditions);

        await RunAsync(Reports("area-then-pass"), NewRun() + "sss\n\n\nq");

        Answers(NewReport("area-then-pass")).Should().Be("session.a skip,session.b skip,home.a skip,home.b skip,home.cut skip,session.dark ok");
    }

    [Fact]
    public async Task U_TakesBackOnlyTheLegsOwnAnswers()
    {
        Variant(c =>
        {
            AddConditions(c);
            c.StepsOf("home").Add(HandsOnFixture.Step("home.cut2", "Do cut two.", "Cut two.", "reduce-motion"));
        });

        await RunAsync(Reports("pass-undo"), NewRun() + FirstLegs + "\n\nu\nuuq");

        output.Should().Contain("home.cut\nSee: Cut.\nEnter ok  i issue  s skip  n note  q stop> ", "nothing of the leg is answered")
            .And.Contain("took back home.cut: ok\n\nDo: Do cut.\n").And.NotContain("took back home.b");
        Answers(NewReport("pass-undo")).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok");
    }

    [Fact]
    public async Task U_InAResumedPass_TakesBackTheAnswerGivenBeforeTheResume()
    {
        Variant(c =>
        {
            AddConditions(c);
            c.StepsOf("home").Add(HandsOnFixture.Step("home.cut2", "Do cut two.", "Cut two.", "reduce-motion"));
        });
        await RunAsync(Reports("pass-undo-resumed"), NewRun() + FirstLegs + "\n\n\nq");

        await RunAsync(Reports("pass-undo-resumed"), Resume() + "\n\nuq");

        output.Should().Contain("took back home.cut: ok\n\nDo: Do cut.\n");
    }

    [Theory]
    [InlineData("pass skipped")]
    [InlineData("area skipped")]
    public async Task AResumedPass_DoesNotOfferToTakeBackItsSkip(string reason)
    {
        Variant(AddConditions);
        await UnfinishedAsync("pass-gains", results: $$"""{"id":"home.old","area":"home","needs":"reduce-motion","answer":"skip","reason":"{{reason}}"}""", areas: """["home"]""");

        await RunAsync(Reports("pass-gains"), Resume() + "s\n\nq");

        output.Should().Contain("home.cut\nSee: Cut.\nEnter ok  i issue  s skip  n note  q stop> q");
    }

    [Fact]
    public async Task AnAreaWhoseEveryCheckNeedsACondition_OpensOnlyInItsPass()
    {
        Variant(c => c.Areas["home"]!["steps"] = new JsonArray(HandsOnFixture.Step("home.cut", "Do cut.", "Cut.", "reduce-motion")));

        await RunAsync(Reports("only-pass"), NewRun(areas: "2") + "\n\n\n");

        output.Should().NotContain("== Home").And.Contain("== Reduce Motion, Home (area 1 of 1) ==");
        NewReport("only-pass")["finished"].Should().NotBeNull();
    }

    [Fact]
    public async Task AnAnswerFromBeforeTheSplit_StaysAsItIs_AndItsAreaIsAskedForTheRest()
    {
        const string old = /*lang=json,strict*/ """{"id":"session.a","area":"session","text":"Check A: see","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"}""";
        await UnfinishedAsync("before", results: old);

        await RunAsync(Reports("before"), Resume() + "\n\nq");

        output.Should().NotContain("] session.a").And.Contain("[Session 2/2 · run 2/4] session.b");
        Report(Path.Combine(Reports("before"), "phone"))["results"]![0]!.ToJsonString().Should().Be(old);
    }

    [Fact]
    public async Task AnUnreadableStatus_StopsTheRun()
    {
        testbed.Failing.Add("status");

        (await RunAsync(Reports("status"), NewRun())).Should().Be(1);

        output.Should().Contain("hands-on: cannot read the testbed's status: run scripts/testbed.sh first");
    }

    [Fact]
    public async Task AnUnreadableStatusAtAnAnswer_RecordsItWithoutKnobsAndBuild_AndTheRunGoesOn()
    {
        (await RunAsync(Reports("status"), NewRun() + "\nr", Fails("status"), "\n", Works("status"), "\nq")).Should().Be(0);

        output.Should().Contain("q stop> \n  the testbed's status could not be read; recorded without its knobs and build\n");
        var results = Report(Path.Combine(Reports("status"), "phone"))["results"]!.AsArray();
        results[0]!.ToJsonString().Should().StartWith("""{"id":"session.a",""").And.Contain(""","knobs":null,"build":null,"answeredAt":""");
        results[1]!["build"].Should().NotBeNull();
        output.Split("could not be read").Should().HaveCount(2, "a readable status is not mentioned");
    }

    [Fact]
    public async Task AnUnreadableStatusAtAnAreaSkip_RecordsTheSkips()
    {
        (await RunAsync(Reports("status"), NewRun(), Fails("status"), "sq")).Should().Be(0);

        Report(Path.Combine(Reports("status"), "phone"))["results"]!.AsArray().Should().HaveCount(2)
            .And.OnlyContain(r => r.ToJsonString().Contains(""","knobs":null,"build":null,""", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARunWithAnInvalidFile_AsksNothing()
    {
        Variant(c => c.Index["areas"]!.AsArray().Add("session"));

        (await RunAsync(Reports("invalid"), NewRun())).Should().Be(1);

        output.Should().Be("hands-on: duplicate area id session\n");
    }

    [Fact]
    public async Task NamedChecks_AreAskedAlone_InTheirAreasFlow()
    {
        named = ["home.b", "session.a"];

        (await RunAsync(Reports("named"), $"{Phone}\n{NoBaseline}iOS\nSafari\n" + "\nr\n\n\n\n\n")).Should().Be(0);

        var report = Report(Path.Combine(Reports("named"), "phone"));
        Answers(report).Should().Be("session.a ok,home.b ok");
        report["checks"]!.ToJsonString().Should().Be("""["home.b","session.a"]""");
        ((string)report["scope"]!).Should().Be("all");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        output.Should().Contain("[Session 1/1 · run 1/2] session.a").And.Contain("[Home 1/1 · run 2/2] home.b")
            .And.Contain("Tap around: Sign in and out.").And.NotContain("Scope?").And.NotContain("Areas (");
    }

    [Fact]
    public async Task ANamedRun_StartsAnew_AndIsResumedWithItsChecks()
    {
        named = ["home.a", "home.b"];
        await UnfinishedAsync("named-resume", day: "01");
        await RunAsync(Reports("named-resume"), $"{Phone}\n{NoBaseline}iOS\nSafari\n\n\nq");
        output.Should().NotContain("Unfinished runs");
        named = null;

        (await RunAsync(Reports("named-resume"), Resume() + "\n\n\n")).Should().Be(0);

        output.Should().Contain("all checks: 1 of 2 answered");
        Answers(NewReport("named-resume")).Should().Be("home.a ok,home.b ok");
        output.Should().NotContain("== Session");
    }

    [Fact]
    public async Task OnlyTheDevicesEveryNamedCheckRunsOn_AreOffered()
    {
        named = ["home.a", "session.c"];

        await RunAsync(Reports("named-device"), "1\nq");

        output.Should().StartWith("  1 Laptop\nDevice? ");
    }

    [Theory]
    [InlineData("there is no check home.z", "home.a", "home.z")]
    [InlineData("session.d is never asked: its notCovered says why", "session.d")]
    [InlineData("no device runs all of session.b, session.c", "session.b", "session.c")]
    public async Task NamedChecksThatCannotBeAsked_StopTheRun(string said, params string[] ids)
    {
        named = ids;

        (await RunAsync(Reports("named-wrong"), "")).Should().Be(1);

        output.Should().Be($"hands-on: {said}\n");
    }

    [Fact]
    public async Task AReportThatVerifiesAnother_IsNoUnfinishedRun()
    {
        await WriteReportAsync("verifying", "20260102T000000Z", """{"device":"phone","scope":"all","verifies":"20260101T000000Z.json","finished":null,"results":[]}""");

        await RunAsync(Reports("verifying"), $"{Phone}\nq");

        output.Should().NotContain("Unfinished runs");
    }
}
