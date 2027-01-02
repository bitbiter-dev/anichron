using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Terminal;
using System.Text.Json.Nodes;
using static Anichron.Tools.Tests.Unit.HandsOn.StartKeys;
using static Anichron.Tools.Tests.Unit.Terminal.ScriptedKeys;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class WizardTests : IAsyncDisposable
{
    private const string BuiltCommit = "b1";

    /// <summary>A build whose checks are the fixture's.</summary>
    private const string Built = $$$"""{"api":{"image":"api:edge","revision":"{{{BuiltCommit}}}"},"worker":{"image":"worker:edge","revision":"{{{BuiltCommit}}}"}}""";

    private readonly ScratchDirectory work = new(Path.GetTempPath(), "hands-on-");
    private readonly string root;
    private readonly FakeTestbed testbed = new();
    private readonly Timeline timeline = new();
    private readonly FakeHandsOnGit git = new();
    private string checks;
    private IReadOnlyList<string>? named;
    private string output = "";
    private Display display = Display.Log;

    public WizardTests()
    {
        root = Path.GetFullPath(work.Path);
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero));
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        checks = HandsOnFixture.Files().WriteTo(root);
        git.Checks[BuiltCommit] = HandsOnFixture.Files().AtCommit(BuiltCommit);
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        work.Dispose();
    }

    private string Reports(string name) => Path.Combine(root, name);

    private ScriptedKeys scripted = new();

    private Task<int> RunAsync(string reports, params object[] keys) => RunSignalledAsync(reports, null, CancellationToken.None, keys);

    private async Task<int> RunSignalledAsync(string reports, string? tick, CancellationToken signal, params object[] keys)
    {
        testbed.Calls.Clear();
        git.Calls.Clear();
        await using var writer = new StringWriter();
        var settings = new HandsOnSettings(checks, reports, Path.Combine(root, "home"), tick);
        scripted = new ScriptedKeys(keys);
        var seams = new WizardSeams(scripted, writer, new PrefixedWriter(writer, "hands-on: "), testbed, git, Substitute.For<IHandsOnGitHub>(), timeline.Clock, display);
        var status = await Dispatched.RunAsync("hands-on", ct => Wizard.RunAsync(settings, seams, new RunRequest(named), ct), writer, signal);
        output = writer.ToString();
        return status;
    }

    private Action Fails(string step) => () => testbed.Failing.Add(step);

    private Action Works(string step) => () => testbed.Failing.Remove(step);

    private static string Read(string path) => File.ReadAllText(path);

    private static string ReportFile(string folder) => Directory.GetFiles(folder, "*.json").Single();

    private static JsonNode Report(string folder) => JsonNode.Parse(Read(ReportFile(folder)))!;

    private Task FinishedAsync(string name, string results, string day = "01")
        => WriteReportAsync(name, $"202601{day}T000000Z", $$"""{"device":"phone","build":{{Built}},"finished":"2026-01-{{day}}T00:10:00Z","results":[{{results}}]}""");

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
        output.Should().Contain("Session (area 1 of 1)").And.Contain("Session 2/2 · run 2/2").And.NotContain("Home (area");
        ((string)doc["scope"]!).Should().Be("blocking");
    }

    [Fact]
    public async Task ACheckRewrittenWhileItsRunIsStopped_IsAskedByTheNextRun_NotTheResumedOne()
    {
        testbed.Build = Built;
        await FinishedAsync("rewritten-stopped", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok"}""");
        await RunAsync(Reports("rewritten-stopped"), NewRun(scope: SinceLast, areas: "1") + "\n\nq");
        Variant(c => c.CheckOf("home", 0)["see"] = "Home A, rewritten.");

        (await RunAsync(Reports("rewritten-stopped"), Resume() + "\n\n\n")).Should().Be(0);

        output.Should().Contain("(since-last; home)").And.Contain("▸ Home B.").And.NotContain("▸ Home A.");
        await RunAsync(Reports("rewritten-stopped"), NewRun(scope: SinceLast) + "\nq");
        output.Should().Contain("See  ▸ Home A, rewritten.\n");
    }

    [Fact]
    public async Task TheScopes_AreOfferedInOrder()
    {
        await RunAsync(Reports("scopes"), NewRun() + "q");

        output.Should().Contain("\n  1 blocking checks only\n  2 all checks\n  3 since the last report: findings, skips, new and outdated checks\nScope? ");
    }

    [Fact]
    public async Task ANewRun_ListsTheAreasItCanAsk_AndEnterTakesThemAll()
    {
        await RunAsync(Reports("areas-all"), NewRun() + "q");

        output.Should().Contain("\nScope?   1 Session\n  2 Home\nAreas (numbers, Enter for all)? OS and version? ")
            .And.Contain("Session (area 1 of 2)");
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
        output.Should().Contain("Home (area 1 of 1)").And.Contain("Home 1/2 · run 1/2").And.NotContain("Session (area");
        testbed.Changes.Should().BeEmpty("an area left out is not set up");
    }

    [Fact]
    public async Task PickedAreas_RunInTheFilesOrder_HoweverTheyAreTyped()
    {
        await RunAsync(Reports("areas-order"), NewRun(areas: " 2  1 2") + "q");

        Report(Path.Combine(Reports("areas-order"), "phone"))["areas"]!.ToJsonString().Should().Be("""["session","home"]""");
        output.Should().Contain("Session (area 1 of 2)");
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
        await FinishedAsync("areas-since", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"skip"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"finding"},{"id":"home.b","do":"Do home B.","see":"Home B.","answer":"ok"}""");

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
        output.Should().Contain($"Resuming {Path.Combine(phone, Stem(phone))}.json (all; home).\n").And.NotContain("Areas (numbers").And.NotContain("Session (area");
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

        output.Should().Contain(".json (all; home).\n").And.Contain("Home (area 1 of 1)");
    }

    [Fact]
    public async Task AResumedReportWithNoAreaLeft_StopsTheRun()
    {
        var file = await UnfinishedAsync("no-area-left", areas: """["gone"]""");

        (await RunAsync(Reports("no-area-left"), Resume())).Should().Be(1);

        output.Should().EndWith($"q stop> \nhands-on: {file} has no area the checklist still has\n");
    }

    [Fact]
    public async Task AResumedRunOfNamedChecks_StopsWhenNoneIsLeft()
    {
        var file = await WriteReportAsync(
            "no-check-left", "20260101T000000Z", /*lang=json,strict*/ """{"device":"phone","scope":"all","checks":["home.gone"],"finished":null,"results":[]}""");

        (await RunAsync(Reports("no-check-left"), Resume())).Should().Be(1);

        output.Should().EndWith($"q stop> \nhands-on: {file} has no check the checklist still has\n");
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
        await FinishedAsync("menu", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"ok"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"finding"}""");
        await UnfinishedAsync("menu", "every", /*lang=json,strict*/ """{"id":"session.a","answer":"ok"}""", "02");
        await UnfinishedAsync(
            "menu", "since-last", /*lang=json,strict*/ """{"id":"home.b","answer":"ok"}""", "03", /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":null},"worker":null}""");
        await UnfinishedAsync(
            "menu", "blocking", "", "04", /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"1234567"}}""", """["home"]""");
        await UnfinishedAsync(
            "menu",
            "all",
            """{"id":"session.a","answer":"skip","reason":"area skipped"},{"id":"session.b","answer":"skip","reason":"area skipped"},{"id":"session.gone","answer":"ok"},{"id":"session.anything-else","answer":"finding"}""",
            "05",
            /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"62ded76abcdef"},"worker":{"image":"worker:edge","revision":"0123456789"}}""");

        (await RunAsync(Reports("menu"), $"{Phone}\n")).Should().Be(0);

        output.Should().EndWith(
            "Device? Unfinished runs:\n"
            + "  1 started 2026-01-05T00:00:00Z, all checks: 2 of 4 answered, api 62ded76, worker 0123456\n"
            + "  2 started 2026-01-04T00:00:00Z, blocking checks only: 0 of 1 answered, api abc, worker 1234567\n"
            + "  3 started 2026-01-03T00:00:00Z, since the last report: findings, skips, new and outdated checks: 1 of 2 answered, api none, worker none\n"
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

        output.Should().Contain($"Enter resume  a abandon  b back  q stop> \nResuming {older} (all).\n").And.Contain("Session (area 1 of 2)");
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
        await FinishedAsync("since-abandoned", """{"id":"session.a","do":"Do A.","see":"Check A.","answer":"finding","answeredAt":"2026-01-01T00:05:00Z"},{"id":"session.b","do":"Do B.","see":"Check B.","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"},{"id":"home.a","do":"Do home A.","see":"Home A.","answer":"finding","answeredAt":"2026-01-01T00:05:00Z"}""");
        await UnfinishedAsync(
            "since-abandoned", results: /*lang=json,strict*/ """{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","answer":"ok","answeredAt":"2026-01-02T00:05:00Z"}""", day: "02", build: Built);

        await RunAsync(Reports("since-abandoned"), NewRun(scope: SinceLast, menu: "1\na") + "\n\nq");

        output.Should().Contain("Scope?   1 Home\nAreas (numbers", "the areas offered count the run just abandoned")
            .And.NotContain("Session (area").And.Contain("Home 1/2 · run 1/2").And.Contain("Home 2/2 · run 2/2");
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
        output.Should().Contain("  $ scripts/testbed.sh phone\nEnter go on  q stop> \n\nSession");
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

        await RunAsync(Reports("knobs-resume"), Resume(preflight: "s") + "q");

        output.Should().Contain("fast mode: JWT__ACCESSTOKENMINUTES=1, Worker__WorkLeaseSeconds=15\n").And.Contain("keep fast mode> s\n  $ scripts/testbed.sh phone\n");
        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ATerminalsEnter_IsTakenAsEnter()
    {
        await RunAsync(Reports("terminal-enter"), NewRun() + "\rq");

        output.Should().Contain("Enter start  s skip area  a areas  q stop> \n").And.Contain("▸ Check A.");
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

        (await RunSignalledAsync(Reports("resume-signal"), null, stop.Token, $"{Phone}\n1\n\n", (Action)stop.Cancel, "s")).Should().Be(Dispatched.SignalCode);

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
    public async Task TheFetchOfMaster_HasTheTerminalToItself()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        var lent = new List<bool>();
        git.OnFetch = () => lent.Add(scripted.IsLent);

        await RunAsync(Reports("lent"), NewRun() + "q");

        lent.Should().Equal(true);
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
        output.Should().NotContain("Tap around: Sign in and out.").And.Contain("Home 1/2 · run 3/4");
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

        output.Should().NotContain("Session (area");
        Answers(Report(Path.Combine(Reports("skip-resume"), "phone"))).Should().Be("session.a skip,session.b skip,home.a ok,home.b ok");
    }

    [Fact]
    public async Task InputEndingDuringTheCountdown_StopsTheRun()
    {
        (await RunAsync(Reports("timer-eof"), NewRun() + "\nr\nt")).Should().Be(0);

        output.Should().Contain("Stopped. Run scripts/hands-on.sh again");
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
            NewRun() + "\nrfseen\n" + $"{e}/with\\ space/shot\\ one.PNG {e}/b.HEIC\n{e}/missing.png {e}/noext\n{e}/noext\n\nfmine\n{e}/note.png\n\nq");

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

        await RunAsync(Reports("images-home"), NewRun() + "\nrfx\n~/shot.png\n\nq");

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

        await RunAsync(Reports("images-plain"), NewRun() + $"\nrfx\n{before}{drop}/{file}{after}\n\nq");

        var phone = Path.Combine(Reports("images-plain"), "phone");
        File.Exists(Path.Combine(phone, Stem(phone), "session.a-1.heic")).Should().BeTrue();
        Directory.GetFiles(drop).Should().BeEmpty();
    }

    [Theory]
    [InlineData("\n\nq")]
    [InlineData("\u001b\n\n\nq")]
    public async Task PathsPastedWithoutEscapes_AreOneALine(string then)
    {
        var drop = Path.Combine(root, "pasted drop");
        Directory.CreateDirectory(drop);
        foreach (var file in new[] { "shot one.png", "shot two.png" })
            await File.WriteAllTextAsync(Path.Combine(drop, file), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-pasted"), NewRun() + "\nrfx\n", new Paste($"{drop}/shot one.png\n{drop}/shot two.png \n"), then);

        Report(Path.Combine(Reports("images-pasted"), "phone"))["results"]![0]!["images"]!.AsArray().Should().HaveCount(2);
        Directory.GetFiles(drop).Should().BeEmpty();
    }

    [Fact]
    public async Task AMissingPathWithSpaces_IsRefused_NamingEachPieceItWasReadAs()
    {
        await RunAsync(Reports("images-pieces"), NewRun() + "\nrfx\n/no/shot one.png\n\nq");

        output.Should().Contain("nothing on that line taken: '/no/shot' 'one.png'\n");
    }

    [Fact]
    public async Task AFileGivenTwice_IsRefused_OnOneLineOrAcrossLines_AndTakenOnce()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "twice.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-twice"), NewRun() + $"\nrfx\n{drop}/twice.png {drop}/twice.png\n{drop}/twice.png\n{drop}/twice.png\n\nq");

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

        await RunAsync(Reports("images-q"), NewRun() + $"\nrfhalf\n{drop}/kept.png\n");

        Answers(Report(Path.Combine(Reports("images-q"), "phone"))).Should().BeEmpty();
        File.Exists(Path.Combine(drop, "kept.png")).Should().BeTrue();
    }

    [Fact]
    public async Task AFailedCommand_SaysSoAndOffersRAgain()
    {
        testbed.Failing.Add("expire-session");

        await RunAsync(Reports("command-fails"), NewRun() + "\nrrs\nq");

        output.Should().Contain("expire-session failed\n  the command failed; r tries again\nr run  s skip  a areas  d details  q stop> r");
        Answers(Report(Path.Combine(Reports("command-fails"), "phone"))).Should().Be("session.a skip");
        Read(Directory.GetFiles(Path.Combine(Reports("command-fails"), "phone"), "session.a.log", SearchOption.AllDirectories).Single())
            .Should().StartWith("$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task AnAnswer_IsRecordedWhenTheTestbedsLogsCannotBeRead()
    {
        testbed.Failing.Add("logs");

        await RunAsync(Reports("no-logs"), NewRun() + "\nrfseen\n\nq");

        var phone = Path.Combine(Reports("no-logs"), "phone");
        Answers(Report(phone)).Should().Be("session.a finding");
        Read(Path.Combine(phone, Stem(phone), "session.a.log")).Should().EndWith("logs failed\n(the testbed's logs could not be read)\n");
    }

    private async Task<string> DroppedAsync(string name)
    {
        var file = Path.Combine(root, "drop's", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "", TestContext.Current.CancellationToken);
        return file;
    }

    [Fact]
    public async Task Esc_FromTheImages_LetsOneBeDropped()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("esc-image"), NewRun() + $"\nrfx\n{file}\n{Esc}\n{Clear}\nq");

        NewReport("esc-image")["results"]![0]!["images"].Should().BeNull();
        File.Exists(file).Should().BeTrue();
    }

    [Fact]
    public async Task Esc_LeavesASkip_BeforeTheCommandRan_AndKeepsItsReason()
    {
        await RunAsync(Reports("esc-skip"), NewRun() + $"\nslat{Esc}se\nq");

        output.Should().Contain("Why (optional)? r run  s skip  a areas  d details  q stop>");
        NewReport("esc-skip")["results"]![0]!["reason"]!.GetValue<string>().Should().Be("late");
        testbed.Changes.Should().Be("fast,normal,unlock");
    }

    [Fact]
    public async Task Esc_KeepsAFileWhosePathHasBlanks_AndARejectedLineLosesNoneGivenBefore()
    {
        var (first, second) = (await DroppedAsync("a.png"), await DroppedAsync("b c.png"));

        await RunAsync(Reports("esc-kept"), NewRun() + $"\nrfx\n\"{first}\"\n{second}{Esc}\n /missing.png\n\n\nq");

        output.Should().Contain("nothing on that line taken: '/missing.png'");
        NewReport("esc-kept")["results"]![0]!["images"]!.AsArray().Should().HaveCount(2);
        File.Exists(first).Should().BeFalse();
        File.Exists(second).Should().BeFalse();
    }

    [Fact]
    public async Task BlockingFindings_ComeFirstInTheReport()
    {
        Variant(c => c.CheckOf("home", 0)["blocking"] = true);

        await RunAsync(Reports("order"), NewRun() + "\nr\nfX\n\n\n\nfX\n\n\n\n");

        Answers(Report(Path.Combine(Reports("order"), "phone"))).Should().Be("home.a finding,session.b finding,session.a ok,home.b ok");
    }

    [Fact]
    public async Task AnAnythingElseLog_HoldsNoEarlierChecksCommand()
    {
        Variant(c => c.StepsOf("session")[1]!["command"] = new JsonArray("unlock"));

        await RunAsync(Reports("else-log"), NewRun() + "\nr\nr\nflater\n\nq");

        var phone = Path.Combine(Reports("else-log"), "phone");
        Read(Path.Combine(phone, Stem(phone), "session.anything-else-1.log")).Should().StartWith("$ scripts/testbed.sh logs ");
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

        output.Should().Contain("\nDo   Open the `burst` case's day.\n\nSee  ▸ The `undated` case is not among `burst`.\nlinks to burst undated\nEnter ok");
        testbed.Calls.Where(c => c.StartsWith("links", StringComparison.Ordinal)).Should().Equal("links burst undated");
    }

    [Fact]
    public async Task AStepWhoseLinksFail_SaysSo_AndItsCheckIsAsked()
    {
        testbed.Failing.Add("links");
        Variant(c => c.StepsOf("home")[0]!["do"] = "Open `burst`.");

        await RunAsync(Reports("links-fail"), NewRun() + "\nr\n\n\n\n\nq");

        output.Should().Contain("Do   Open `burst`.\n\nSee  ▸ Home A.\nlinks failed\nEnter ok");
        Answers(NewReport("links-fail")).Should().Be("session.a ok,session.b ok,home.a ok");
    }

    [Fact]
    public async Task ACheckAddedBeforeAnsweredOnes_IsAsked_AndTheAnsweredOnesAreNot()
    {
        await RunAsync(Reports("added"), NewRun() + "\nr\nq");
        AddFirstCheck();

        await RunAsync(Reports("added"), Resume() + "\n\nq");

        output.Should().Contain("Session 1/3 · run 1/5").And.Contain("Session 3/3 · run 3/5")
            .And.NotContain("▸ Check A.");
    }

    [Fact]
    public async Task AnAreaWhoseAnythingElseEnded_IsNotAskedAgainOnResume()
    {
        await RunAsync(Reports("ended"), NewRun() + "\nr\n\n\nq");
        await RunAsync(Reports("ended"), Resume() + "\n\n\n\n");

        output.Should().NotContain("Session (area").And.Contain("Home 1/2 · run 3/4");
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

        output.Should().NotContain("Session (area").And.Contain("Home (area 2 of 2)");
        var doc = Report(Path.Combine(Reports("partly"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.b skip");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task ARunStoppedAtALaterAreasAnythingElse_AsksItAgainOnResume()
    {
        await RunAsync(Reports("else-home"), NewRun() + "\nr\n\n\n\n\n\nq");
        await RunAsync(Reports("else-home"), Resume());

        output.Should().NotContain("Session (area").And.Contain("Tap around: Scroll.\nAnything else?");
    }

    [Fact]
    public async Task ADoneAreaThatGainsACheck_IsNotOpenedAgain()
    {
        await RunAsync(Reports("done-gains"), NewRun() + "\nr\n\n\nq");
        Variant(c => c.StepsOf("session").Add(HandsOnFixture.Step("session.new")));

        await RunAsync(Reports("done-gains"), Resume() + "q");

        output.Should().NotContain("Session (area").And.Contain("Home (area 2 of 2)");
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
        output.Should().Contain("Resuming ").And.Contain("Session 2/2 · run 2/4")
            .And.NotContain("The testbed runs another build");
        testbed.Calls.Should().NotContain("pull");
        var doc = Report(phone);
        $"{doc["scope"]} {doc["os"]} {Answers(doc)}".Should().Be("all iOS session.a ok,session.b skip,home.a ok,home.b ok");
        ((string)doc["results"]![1]!["reason"]!).Should().Be("no time");
        doc["finished"].Should().NotBeNull();
        output.Should().Contain("\nAnswers: 3 ok, 0 finding, 1 skip\nBlocking findings: none\n", "the counts take in the answers given before the resume");
    }

    [Fact]
    public async Task TheEndOfARun_ListsEveryBlockingFinding_InTheReportsOrder()
    {
        await RunAsync(Reports("two-blocking"), NewRun() + "\nrfseen A\n\n\n\n\n\nfseen B\n\n\n");

        output.Should().Contain("\nAnswers: 2 ok, 2 finding, 0 skip\nBlocking findings: session.a, home.b\n");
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
        await RunAsync(Reports("else"), Resume() + "eflater\n\n\n\n\n\n\n");

        Answers(Report(Path.Combine(Reports("else"), "phone"))).Should().Be("session.anything-else finding,session.a ok,session.b ok,home.a ok,home.b ok");
        testbed.Changes.Should().BeEmpty();
        output.Should().Contain("Tap around: Sign in and out.\nAnything else?\nf finding  Enter done  b last answer  a areas  q stop> f\n", "other keys do nothing");
    }

    [Fact]
    public async Task EachAnythingElseFinding_IsNumbered()
    {
        await RunAsync(Reports("else-twice"), NewRun() + "\nr\n\nffirst\n\nfsecond\n\nq");

        var phone = Path.Combine(Reports("else-twice"), "phone");
        Directory.GetFiles(Path.Combine(phone, Stem(phone))).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Should().Equal("session.a.log", "session.anything-else-1.log", "session.anything-else-2.log");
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

        output.Should().Contain("fast failed\n  the setup [\"fast\"] failed\nr try again  s skip area  q stop> r\n  $ scripts/testbed.sh fast\n\nSession 1/2 · run 1/4\n");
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
        output.Should().Contain("Home (area 2 of 2)").And.Contain("Home 1/2 · run 3/4");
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
        output.Should().Contain("Enter ok  f finding  s skip  r run again  a areas  d details  q stop> r\n  $ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\nEnter ok  f finding  s skip  r run again  a areas  d details  q stop> r\n  $ scripts/testbed.sh expire-session mira\nexpire-session failed\n  the command failed; r tries again\nEnter ok  f finding  s skip  r run again  a areas  d details  q stop> \n");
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
    public async Task ASignalDuringAReset_RunsTheWholeResetAgain()
    {
        using var stop = new CancellationTokenSource();
        testbed.OnRun = line =>
        {
            if (line != "normal" || stop.IsCancellationRequested)
                return;
            stop.Cancel();
            stop.Token.ThrowIfCancellationRequested();
        };

        (await RunSignalledAsync(Reports("reset-signal"), null, stop.Token, NewRun() + "\nr\n\n\n")).Should().Be(Dispatched.SignalCode);

        testbed.Changes.Should().Be("fast,expire-session mira,normal,normal,unlock");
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

        await RunAsync(Reports("split"), NewRun() + "\nr\nfseen\n\nq");

        output.Should().Contain("See  ▸ Check A.  blocking\n       Check A2.\n")
            .And.Contain("See    Check A.  blocking  ok\n     ▸ Check A2.\n$ scripts/testbed.sh fast\n$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\nEnter ok  f finding  s skip  r run again  b last answer  a areas  d details  q stop> f");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        var phone = Path.Combine(Reports("split"), "phone");
        Answers(Report(phone)).Should().Be("session.a2 finding,session.a ok");
        foreach (var check in new[] { "session.a", "session.a2" })
            Read(Path.Combine(phone, Stem(phone), $"{check}.log")).Should().StartWith("$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\n$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task ASkipBeforeTheCommand_LeavesItToTheStepsNextCheck()
    {
        Variant(SplitFirstStep);

        await RunAsync(Reports("split-skip"), NewRun() + "\ns\nr\nq");

        output.Should().Contain("     ▸ Check A2.\n$ scripts/testbed.sh fast\nr run  s skip  b last answer  a areas  d details  q stop> r");
        Answers(NewReport("split-skip")).Should().Be("session.a skip,session.a2 ok");
    }

    [Fact]
    public async Task AStepsSetup_RunsBeforeItIsShown()
    {
        Variant(c => c.StepsOf("session")[1]!["setup"] = JsonNode.Parse("""[["due", "crawl"], ["delete"]]"""));

        await RunAsync(Reports("step-setup"), NewRun() + "\nr\nq");

        testbed.Changes.Should().Be("fast,expire-session mira,due crawl,delete,normal,unlock");
        output.Should().Contain("  $ scripts/testbed.sh due crawl\n  $ scripts/testbed.sh delete\n\nSession 2/2 · run 2/4\n");
    }

    [Fact]
    public async Task AStepsSetupGivenUp_SkipsTheRestOfTheArea_AfterItsReset()
    {
        Variant(c => c.StepsOf("session")[1]!["setup"] = JsonNode.Parse("""[["delete"]]"""));
        testbed.Failing.Add("delete");

        await RunAsync(Reports("step-setup-fails"), NewRun() + "\nr\nrsq");

        output.Should().Contain("  the setup [\"delete\"] failed\nr try again  s skip area  q stop> r\n").And.NotContain("Do   Do B.").And.Contain("Home (area 2 of 2)");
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

        output.Should().Contain("Home 2/2 · run 4/7")
            .And.Contain("\nTurn Reduce Motion on.\nEnter start  s skip pass  b last answer  a areas  q stop> \n\nReduce Motion, Home (area 1 of 1)\n")
            .And.Contain("\nReduce Motion, Home 1/1 · run 5/7\n").And.Contain("d details  q stop> \n\nTurn Reduce Motion off.\nDark appearance\n").And.Contain("\nSet the device to dark.\n")
            .And.Contain("Dark appearance, Session (area 1 of 2)").And.Contain("Dark appearance, Home 1/1 · run 7/7")
            .And.Contain("\nSet the device to light.\n\nReport: ");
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

        output.Should().NotContain("Dark appearance, Session (area").And.NotContain("Set the device to light.");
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

        output.Should().NotContain("Session (area").And.NotContain("Turn Reduce Motion on.").And.NotContain("Dark appearance, Session")
            .And.Contain("\nSet the device to dark.\n").And.Contain("Dark appearance, Home (area 2 of 2)");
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
    public async Task AnAreaWhoseEveryCheckNeedsACondition_OpensOnlyInItsPass()
    {
        Variant(c => c.Areas["home"]!["steps"] = new JsonArray(HandsOnFixture.Step("home.cut", "Do cut.", "Cut.", "reduce-motion")));

        await RunAsync(Reports("only-pass"), NewRun(areas: "2") + "\n\n\n");

        output.Should().NotContain("\nHome (area").And.Contain("Reduce Motion, Home (area 1 of 1)");
        NewReport("only-pass")["finished"].Should().NotBeNull();
    }

    [Fact]
    public async Task AnAnswerFromBeforeTheSplit_StaysAsItIs_AndItsAreaIsAskedForTheRest()
    {
        const string old = /*lang=json,strict*/ """{"id":"session.a","area":"session","text":"Check A: see","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"}""";
        await UnfinishedAsync("before", results: old);

        await RunAsync(Reports("before"), Resume() + "\n\nq");

        output.Should().NotContain("▸ Check A.").And.Contain("Session 2/2 · run 2/4");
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

        output.Should().Contain("q stop> \n\nthe testbed's status could not be read; recorded without its knobs and build\nSession 2/2");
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
        output.Should().Contain("\nSession 1/1 · run 1/2\n").And.Contain("\nHome 1/1 · run 2/2\n")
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
        output.Should().NotContain("\nSession");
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
        await WriteReportAsync("verifying", "20260102T000000Z", /*lang=json,strict*/ """{"device":"phone","scope":"all","verifies":"20260101T000000Z.json","finished":null,"results":[]}""");

        await RunAsync(Reports("verifying"), $"{Phone}\nq");

        output.Should().NotContain("Unfinished runs");
    }

    private static JsonNode ResultOf(JsonNode report, string id) => report["results"]!.AsArray().Single(result => (string)result!["id"]! == id)!;

    private static IEnumerable<string> FilesOf(string phone) => Directory.GetFiles(Path.Combine(phone, Stem(phone))).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal);

    private static string Last(string text, string from) => text[text.LastIndexOf(from, StringComparison.Ordinal)..];

    [Fact]
    public async Task ARunOnThePhone_AsksEveryCheck_AndWritesTheReport()
    {
        var status = await RunAsync(
            Reports("all"),
            NewRun(os: "iOS 26.1", browser: "Safari 26.1") + "\nrfwrong A\n\ns\nfa remark\n\n\n\nfwrong H\n\n=1\n\n");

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
            "session.a finding,home.b finding,session.anything-else finding,home.a finding,session.b skip",
            "blocking findings come first, then other findings, then the rest in the order answered; the device filter and notCovered leave checks out");
        var results = doc["results"]!.AsArray();
        Without(results[0], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","blocking":true,"refs":["#1"],"answer":"finding","finding":"wrong A","log":"{{stem}}/session.a.log","number":1}""");
        Without(results[1], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"home.b","area":"home","do":"Do home B.","see":"Home B.","blocking":true,"refs":[],"answer":"finding","sameAs":1,"log":"{{stem}}/home.b.log"}""");
        Without(results[2], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.anything-else","area":"session","do":"Sign in and out.","see":"Anything else?","blocking":false,"refs":[],"answer":"finding","finding":"a remark","log":"{{stem}}/session.anything-else-1.log","number":2}""");
        ((int)results[3]!["number"]!).Should().Be(3);
        Without(results[4], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.b","area":"session","do":"Do B.","see":"Check B.","blocking":false,"refs":[],"answer":"skip","log":"{{stem}}/session.b.log"}""");
        string.Join(',', results.Select(r => $"{r!["id"]} {r["knobs"]!.ToJsonString()}")).Should().Be(
            """session.a {"JWT__ACCESSTOKENMINUTES":"1"},home.b {},session.anything-else {"JWT__ACCESSTOKENMINUTES":"1"},home.a {},session.b {"JWT__ACCESSTOKENMINUTES":"1"}""",
            "each result records the knobs active when it was answered");
        results.Should().OnlyContain(r => string.CompareOrdinal((string)r["shownAt"]!, (string)r["answeredAt"]!) < 0);
        FilesOf(phone).Should().Equal("home.a.log", "home.b.log", "session.a.log", "session.anything-else-1.log", "session.b.log");
        Read(Path.Combine(phone, stem, "session.a.log")).Should().Be(
            $"$ scripts/testbed.sh expire-session mira\nexpired 1 of mira's sessions\n$ scripts/testbed.sh logs {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n"
            + $"log {results[0]!["shownAt"]} {results[0]!["answeredAt"]}\n");
        Read(Path.Combine(phone, stem, "session.b.log")).Should().NotContain("expire-session");
        output.Should().Contain("Areas (numbers, Enter for all)? OS and version? Browser and version (or the app)? ")
            .And.Contain("\nSession (area 1 of 2)\n░░░░░░░░░░░░░░░░░░░░  0 ok, 0 finding, 0 skip\n\nSigning in and out.\nStart in: Signed out\nEnter start  s skip area  a areas  q stop> \n")
            .And.Contain("\n\nSession 1/2 · run 1/4\n░░░░░░░░░░░░░░░░░░░░  0 ok, 0 finding, 0 skip\n\nDo   Do A.\n     r runs: scripts/testbed.sh expire-session mira\n\nSee  ▸ Check A.  blocking\n$ scripts/testbed.sh fast\nr run  s skip  a areas  d details  q stop> r\n")
            .And.Contain("expired 1 of mira's sessions\nEnter ok  f finding  s skip  r run again  a areas  d details  q stop> f\n  Esc goes back; what you typed stays\nWhat is wrong? Images (drag them in, Enter when done; they move beside the report)? ")
            .And.Contain("\nSession 2/2 · run 2/4\n█████░░░░░░░░░░░░░░░  0 ok, 1 finding, 0 skip · about 1 min left\n")
            .And.Contain("Enter ok  f finding  = same as  s skip  t timer  b last answer  a areas  d details  q stop> s\n  Esc goes back; what you typed stays\nWhy (optional)? \nSession\n██████████░░░░░░░░░░  0 ok, 1 finding, 1 skip · about 1 min left\n\nTap around: Sign in and out.\nAnything else?\nf finding  = same as  Enter done  b last answer  a areas  q stop> f\n")
            .And.Contain("Home (area 2 of 2)").And.Contain("Home 2/2 · run 4/4")
            .And.Contain("  F3 wrong H\n  F2 a remark\n  F1 wrong A\nSame as which finding (its number)? ")
            .And.EndWith(
                $"\n\nReport: {Path.Combine(phone, stem)}.json\n"
                + "Answers: 0 ok, 4 finding, 1 skip\n"
                + "Blocking findings: session.a, home.b\n"
                + $"Turn it into issues with:\n/hands-on-report {Path.Combine(phone, stem)}.json\n");
    }

    [Theory]
    [InlineData("i")]
    [InlineData("n")]
    [InlineData("o")]
    [InlineData("u")]
    [InlineData("b")]
    [InlineData("c")]
    [InlineData("x")]
    [InlineData("=")]
    [InlineData("t")]
    public async Task AKeyTheViewDoesNotName_DoesNothing(string key)
    {
        await RunAsync(Reports("no-key"), NewRun() + $"\nr{key}q");

        Answers(NewReport("no-key")).Should().BeEmpty();
        output.Should().Contain("r run again  a areas  d details  q stop> q\n");
    }

    [Fact]
    public async Task AKeyDuringTheCountdown_Answers()
    {
        await RunAsync(Reports("timer"), NewRun() + "\nr\nt\n\nq");

        Answers(NewReport("timer")).Should().Be("session.a ok,session.b ok");
        output.Should().Contain("q stop> t\n\r\u001b[K3s left> \n");
    }

    [Fact]
    public async Task TDuringTheCountdown_RestartsIt_AndOtherKeysAreIgnored()
    {
        await RunAsync(Reports("timer-t"), NewRun() + $"\nr\nt{Tick}xt{Tick}q");

        output.Should().Contain("t\n\r\u001b[K3s left> \r\u001b[K2s left> \r\u001b[K2s left> \r\u001b[K3s left> \r\u001b[K2s left> q\n");
    }

    [Fact]
    public async Task TheCountdown_CountsToItsEnd_ThenRingsAndPromptsAgain()
    {
        await RunAsync(Reports("countdown"), NewRun() + $"\nr\nt{Tick}{Tick}{Tick}\nq");

        output.Should().Contain("1s left> \r\u001b[K\aEnter ok  f finding  s skip  t timer  b last answer  a areas  d details  q stop> \n");
        Answers(NewReport("countdown")).Should().Be("session.a ok,session.b ok");
    }

    [Fact]
    public async Task ANewRun_OffersTheDevicesLastOsAndBrowser_ToConfirmOrEdit()
    {
        await RunAsync(Reports("again-os"), NewRun(os: "iOS 26.1", browser: "Safari 26.1") + "ssq");
        await RunAsync(Reports("again-os"), NewRun(os: "", browser: "!") + "q");

        var last = Directory.GetFiles(Path.Combine(Reports("again-os"), "phone"), "*.json").Order(StringComparer.Ordinal).Last();
        var doc = JsonNode.Parse(Read(last))!;
        $"{doc["os"]}, {doc["browser"]}".Should().Be("iOS 26.1, Safari 26.1!");
    }

    [Fact]
    public async Task AFinding_NeedsALine()
    {
        await RunAsync(Reports("empty-line"), NewRun() + "\nrf\n \ntorn\n\nq");

        ((string)ResultOf(NewReport("empty-line"), "session.a")["finding"]!).Should().Be("torn");
        output.Split("What is wrong? ").Should().HaveCount(4);
    }

    [Fact]
    public async Task APasteWithLineBreaks_IsOneFinding_AndAnswersNoLaterCheck()
    {
        await RunAsync(Reports("paste"), NewRun() + "\nrf", new Paste("torn\n\nskips a frame\n"), "\n\nq");

        Answers(NewReport("paste")).Should().Be("session.a finding");
        ((string)NewReport("paste")["results"]![0]!["finding"]!).Should().Be("torn skips a frame");
    }

    [Fact]
    public async Task Esc_LeavesAFinding_AndItsTextIsThereAgain_WithoutTheCommandRunAgain()
    {
        await RunAsync(Reports("esc"), NewRun() + $"\nrftorn{Esc}f edge\n\nq");

        ((string)NewReport("esc")["results"]![0]!["finding"]!).Should().Be("torn edge");
        output.Should().Contain("What is wrong? Enter ok  f finding");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task Esc_FromTheImages_GoesBackToTheLine_WithTheImagesGiven()
    {
        var (first, second) = (await DroppedAsync("a b.png"), await DroppedAsync("c.png"));

        await RunAsync(Reports("esc-line"), NewRun() + $"\nrfseen\n{first}\n\"{second}\"{Esc}!\n\n\nq");

        var result = NewReport("esc-line")["results"]![0]!;
        ((string)result["finding"]!).Should().Be("seen!");
        result["images"]!.AsArray().Should().HaveCount(2);
        File.Exists(first).Should().BeFalse("the image moved beside the report");
    }

    [Fact]
    public async Task ALineLeftWithEsc_IsThereAfterAVisitOfAnotherAnswer()
    {
        await RunAsync(Reports("esc-visit"), NewRun() + $"\nr\nfto{Esc}bcfrn\n\nq");

        ((string)ResultOf(NewReport("esc-visit"), "session.b")["finding"]!).Should().Be("torn");
    }

    [Fact]
    public async Task ALineLeftAtAnythingElse_IsThereAgain_AndTheNextOneStartsEmpty()
    {
        await RunAsync(Reports("esc-else"), NewRun() + $"\nr\n\nfon{Esc}fe\n\nftwo\n\nq");

        NewReport("esc-else")["results"]!.AsArray().Select(result => (string?)result!["finding"]).OfType<string>().Should().Equal("one", "two");
    }

    [Fact]
    public async Task AnAnswer_DropsTheTextTypedForAnotherKind()
    {
        await RunAsync(Reports("drop-text"), NewRun() + $"\nrfold{Esc}\nbfnew\n\nq");

        ((string)NewReport("drop-text")["results"]![0]!["finding"]!).Should().Be("new");
    }

    [Fact]
    public async Task B_ShowsTheLastAnswer_AndCGoesBackToWhereTheRunStands()
    {
        await RunAsync(Reports("visit"), NewRun() + "\nr\nbcq");

        output.Should().Contain("b last answer  a areas  d details  q stop> b\n\nSession 1/2 · run 1/4\n")
            .And.Contain("See  ▸ Check A.  blocking\n\nAnswered: ok\n")
            .And.Contain("Enter ok  f finding  s skip  r run again  c continue the run  a areas  d details  q stop> c\n\nSession 2/2 · run 2/4\n")
            .And.NotContain("is not set up now");
        Answers(NewReport("visit")).Should().Be("session.a ok");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock", "a visit runs nothing by itself");
    }

    [Fact]
    public async Task Esc_LeavesAVisit()
    {
        await RunAsync(Reports("visit-esc"), NewRun() + $"\nr\nb{Esc}q");

        output.Should().Contain("q stop> c\n\nSession 2/2 · run 2/4\n");
    }

    [Fact]
    public async Task B_OnAVisit_ShowsTheAnswerBeforeIt_AnythingElseIncluded()
    {
        await RunAsync(Reports("visit-back"), NewRun() + "\nr\n\nflater\n\nbbbq");

        output.Should().Contain("Answered: finding F1: later\nf finding  x remove  c continue the run  b last answer  a areas  d details  q stop> b\n\nSession 2/2 · run 2/4\n")
            .And.Contain("t timer  c continue the run  b last answer  a areas  d details  q stop> b\n\nSession 1/2 · run 1/4\n")
            .And.EndWith("  $ scripts/testbed.sh unlock\n");
    }

    [Fact]
    public async Task B_TakesTheLaterCheck_OfAnswersGivenInOneSecond()
    {
        timeline.Clock.AutoAdvanceAmount = TimeSpan.Zero;

        await RunAsync(Reports("visit-tie"), NewRun() + "\nr\n\nbq");

        Last(output, "Session ").Should().StartWith("Session 2/2");
    }

    [Fact]
    public async Task B_PassesOverChecksSkippedWithTheirArea()
    {
        await RunAsync(Reports("visit-skipped"), NewRun() + "s\n\nbq");
        output.Should().Contain("Home 1/2 · run 3/4\n").And.NotContain("Session 2/2");

        await RunAsync(Reports("visit-only-skipped"), NewRun() + "sbq");
        output.Should().Contain("Enter start  s skip area  a areas  q stop> q\n");
    }

    [Fact]
    public async Task AVisitAfterAResume_ReachesAnEarlierAreasAnswer_AndSaysItIsNotSetUp()
    {
        await RunAsync(Reports("visit-resume"), NewRun() + "\nr\n\n\nq");
        await RunAsync(Reports("visit-resume"), Resume() + "bq");

        output.Should().Contain("Answered: ok\nSession is not set up now, so the device may show something else.\nEnter ok");
        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ReplacingAnAnswerWithItsOwnKind_ChangesOnlyWhatItSays()
    {
        var (first, second) = (await DroppedAsync("a.png"), await DroppedAsync("b.png"));
        await RunAsync(Reports("same-kind"), NewRun() + $"\nrftorn\n{first}\n\nq");
        var phone = Path.Combine(Reports("same-kind"), "phone");
        var before = ResultOf(Report(phone), "session.a").DeepClone();
        testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("same-kind"), Resume() + $"bf edge\n \"{second}\"\n\nq");

        var after = ResultOf(Report(phone), "session.a");
        ((string)after["finding"]!).Should().Be("torn edge");
        after["images"]!.ToJsonString().Should().Be($"[\"{Stem(phone)}/session.a-1.png\",\"{Stem(phone)}/session.a-2.png\"]");
        Without(after, "finding", "images").Should().Be(Without(before, "finding", "images"));
        FilesOf(phone).Should().Equal("session.a-1.png", "session.a-2.png", "session.a.log");
    }

    [Fact]
    public async Task AnImageLeftOutOfAChangedFinding_GoesBackWhereItCameFrom()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("image-out"), NewRun() + $"\nrftorn\n{file}\n\nbf\n{Clear}\nq");

        File.Exists(file).Should().BeTrue();
        var result = ResultOf(NewReport("image-out"), "session.a");
        result["images"].Should().BeNull();
        ((int)result["number"]!).Should().Be(1);
    }

    [Fact]
    public async Task ASkipsReason_IsThereToEdit()
    {
        await RunAsync(Reports("skip-edit"), NewRun() + "\nsso\nbson\nq");

        ((string)ResultOf(NewReport("skip-edit"), "session.a")["reason"]!).Should().Be("soon");
    }

    [Fact]
    public async Task ReplacingAFindingWithOk_IsANewAnswer_AndItsImagesAndLogGo()
    {
        var file = await DroppedAsync("a.png");
        await RunAsync(Reports("other-kind"), NewRun() + $"\nr\nftorn\n{file}\n\n", (Action)(() => testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":null}"""), "b\nq");

        var phone = Path.Combine(Reports("other-kind"), "phone");
        var result = ResultOf(Report(phone), "session.b");
        ((string)result["answer"]!).Should().Be("ok");
        ((string)result["build"]!["api"]!["revision"]!).Should().Be("later");
        result.AsObject().Select(field => field.Key).Should().NotContain(["finding", "number", "images", "log"]);
        File.Exists(file).Should().BeTrue();
        FilesOf(phone).Should().Equal("session.a.log");
        output.Should().NotContain("stays at").And.NotContain("stays beside");
    }

    [Fact]
    public async Task ReplacingAnOkWithAFinding_StampsTheVisit_AndKeepsItsStepsCommandLog()
    {
        Variant(SplitFirstStep);

        await RunAsync(Reports("to-finding"), NewRun() + "\nr\nbftorn\n\nq");

        var phone = Path.Combine(Reports("to-finding"), "phone");
        var result = ResultOf(Report(phone), "session.a");
        $"{result["answer"]} {result["number"]}".Should().Be("finding 1");
        Read(Path.Combine(phone, Stem(phone), "session.a.log")).Should().StartWith("$ scripts/testbed.sh expire-session mira\n")
            .And.EndWith($"log {result["shownAt"]} {result["answeredAt"]}\n");
        output.Should().Contain("Session 2/3 · run 2/5\n████░░░░░░░░░░░░░░░░  0 ok, 1 finding, 0 skip");
    }

    [Fact]
    public async Task AnImageFromBeforeTheResume_StaysBesideTheReport_AndTheNextViewSaysWhere()
    {
        var file = await DroppedAsync("a.png");
        await RunAsync(Reports("image-stays"), NewRun() + $"\nrftorn\n{file}\n\nq");

        await RunAsync(Reports("image-stays"), Resume() + "b\nq");

        var phone = Path.Combine(Reports("image-stays"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        output.Should().Contain($"\n{kept} stays beside the report\nSession (area 1 of 2)\n");
        FilesOf(phone).Should().Equal("session.a-1.png");
    }

    [Fact]
    public async Task AnImageWhosePlaceIsTakenAgain_StaysBesideTheReport_AndSaysWhere()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("image-taken"), NewRun() + $"\nrftorn\n{file}\n\n", () => File.WriteAllText(file, ""), "b\nq");

        var phone = Path.Combine(Reports("image-taken"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        output.Should().Contain($"\n{file} stays at {kept}\n");
    }

    [Fact]
    public async Task ANoticeOfTheLastAnswer_IsSaidWhenTheRunStops()
    {
        await RunAsync(Reports("last-notice"), NewRun() + "s", Fails("status"), "s");

        output.Should().Contain("\nthe testbed's status could not be read; recorded without its knobs and build\n\nReport: ");
    }

    [Fact]
    public async Task X_RemovesAnAnythingElseFinding_WithItsLog()
    {
        await RunAsync(Reports("remove"), NewRun() + "\nr\n\nfone\n\nftwo\n\nbxq");

        NewReport("remove")["results"]!.AsArray().Select(result => (string?)result!["finding"]).OfType<string>().Should().Equal("one");
        Answers(NewReport("remove")).Should().Be("session.anything-else finding,session.a ok,session.b ok");
        FilesOf(Path.Combine(Reports("remove"), "phone")).Should().Equal("session.a.log", "session.anything-else-1.log");
    }

    [Fact]
    public async Task F_OnAnAnythingElseFinding_EditsItsLine()
    {
        await RunAsync(Reports("else-edit"), NewRun() + "\nr\n\nfone\n\nbf!\n\nq");

        ((string)ResultOf(NewReport("else-edit"), "session.anything-else")["finding"]!).Should().Be("one!");
        FilesOf(Path.Combine(Reports("else-edit"), "phone")).Should().Equal("session.a.log", "session.anything-else-1.log");
    }

    [Fact]
    public async Task SameAs_TakesOnlyANumberOfAnotherFinding()
    {
        await RunAsync(Reports("same-as"), NewRun() + "\nrftorn\n\n=0\n2\nx\nF1\nq");

        output.Split("Same as which finding (its number)? ").Should().HaveCount(5);
        ((int)ResultOf(NewReport("same-as"), "session.b")["sameAs"]!).Should().Be(1);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\u001b")]
    public async Task SameAs_IsLeftByAnEmptyLineOrEsc(string leave)
    {
        await RunAsync(Reports("same-left"), NewRun() + $"\nrftorn\n\n={leave}q");

        Answers(NewReport("same-left")).Should().Be("session.a finding");
    }

    [Fact]
    public async Task AFindingOthersRepeat_HandsItsLineNumberAndImagesToTheEarliest_WhenItBecomesOk()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("heir"), NewRun() + $"\nrftorn\n{file}\n\n=1\n=1\naF1\n\nq");

        var phone = Path.Combine(Reports("heir"), "phone");
        var doc = Report(phone);
        var heir = ResultOf(doc, "session.b");
        $"{heir["finding"]} {heir["number"]} {heir["sameAs"]} {heir["images"]!.ToJsonString()}".Should().Be($"torn 1  [\"{Stem(phone)}/session.a-1.png\"]");
        ((int)ResultOf(doc, "session.anything-else")["sameAs"]!).Should().Be(1);
        ((string)ResultOf(doc, "session.a")["answer"]!).Should().Be("ok");
        File.Exists(file).Should().BeFalse();
    }

    [Fact]
    public async Task AFindingOthersRepeat_HandsItsLineOver_WhenItRepeatsAnother()
    {
        await RunAsync(Reports("heir-same"), NewRun() + "\nrftorn\n\n=1\nflate\n\naF1\n=2\nq");

        var doc = NewReport("heir-same");
        Without(ResultOf(doc, "session.a"), "knobs", "build", "answeredAt", "shownAt", "log", "do", "see", "refs").Should().Be(
            /*lang=json,strict*/ """{"id":"session.a","area":"session","blocking":true,"answer":"finding","sameAs":2}""");
        var heir = ResultOf(doc, "session.b");
        $"{heir["finding"]} {heir["number"]} {heir["sameAs"]}".Should().Be("torn 1 ");
    }

    [Fact]
    public async Task AFindingNoOtherRepeats_KeepsItsImages_WhenItRepeatsAnother()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("same-image"), NewRun() + $"\nrftorn\n\nflate\n{file}\n\nb=1\nq");

        var result = ResultOf(NewReport("same-image"), "session.b");
        $"{result["finding"]}{result["number"]} {result["sameAs"]}".Should().Be(" 1");
        result["images"]!.AsArray().Should().ContainSingle();
    }

    [Fact]
    public async Task ARepeatThatGetsItsOwnLine_TakesTheNextNumber()
    {
        await RunAsync(Reports("own-line"), NewRun() + "\nrftorn\n\n=1\nbfother\n\nq");

        var result = ResultOf(NewReport("own-line"), "session.b");
        $"{result["finding"]} {result["number"]} {result["sameAs"]}".Should().Be("other 2 ");
    }

    [Fact]
    public async Task TheOverview_ListsTheAreas_WithTheirProgressAndFindings()
    {
        await RunAsync(Reports("overview"), NewRun() + "\nrftorn\n\n=1\nfmore\n\na\nq");

        output.Should().Contain(
            "\nAreas\n██████████░░░░░░░░░░  0 ok, 3 finding, 0 skip · about 1 min left\n\n"
            + "  1  Session  2 of 2\n     finding F1: torn\n     finding, same as F1: torn\n     finding F2: more\n  2  Home  0 of 2\n"
            + "Area, or finding as F1 (Enter goes back)? ");
    }

    [Fact]
    public async Task AnAreaInTheOverview_ListsItsChecks_AndANumberOpensAnAnsweredOne()
    {
        await RunAsync(Reports("overview-area"), NewRun() + "\nr\nsno time\nfmore\n\n\na0\n3\n1\n4\n2\nq");

        output.Should().Contain("\nSession\n\n  1  Check A.  ok\n  2  Check B.  skip: no time\n  3  Anything else?  finding F1: more\nAnswered check, or finding as F1 (Enter goes back)? ");
        output.Split("Area, or finding as F1 (Enter goes back)? ").Should().HaveCount(4, "0 and 3 are no areas");
        output.Split("Answered check, or finding as F1 (Enter goes back)? ").Should().HaveCount(3, "4 is no check");
        Last(output, "Session 2/2").Should().Contain("Answered: skip: no time\n");
    }

    [Fact]
    public async Task ACheckWithoutAnAnswer_IsNotOpened_AndAnEmptyLineGoesBackALevel()
    {
        await RunAsync(Reports("overview-back"), NewRun() + "\nr\na1\n2\n\nf1\nq");

        output.Should().Contain("  2  Check B.  not answered\n");
        output.Split("Area, or finding as F1 (Enter goes back)? ").Should().HaveCount(4);
    }

    [Fact]
    public async Task AFindingsNumber_OpensIt_FromAnAreasListToo()
    {
        await RunAsync(Reports("overview-finding"), NewRun() + "\nrftorn\n\na2\nf1\nq");

        Last(output, "Session 1/2").Should().Contain("Answered: finding F1: torn\n");
    }

    [Fact]
    public async Task AVisitLeftForTheOverview_GoesOnWithTheAnswerPicked_OrStays()
    {
        await RunAsync(Reports("overview-visit"), NewRun() + "\nr\n\nba\na1\n1\ncq");

        var visits = output.Split("Answered: ok\n").Length - 1;
        visits.Should().Be(3, "the overview left with an empty line shows the visited answer again");
        Last(output, "Tap around").Should().EndWith("unlock\n");
    }

    [Fact]
    public async Task ARunOverPickedAreas_ListsOnlyThose()
    {
        await RunAsync(Reports("overview-picked"), NewRun(areas: "2") + "a\nq");

        output.Should().Contain("\n\n  1  Home  0 of 2\nArea, or");
    }

    [Fact]
    public async Task AnAreaSkippedWhole_CanStillBeAnswered()
    {
        await RunAsync(Reports("skip-answered"), NewRun() + "sa1\n1\n\nq");

        Answers(NewReport("skip-answered")).Should().Be("session.b skip,session.a ok");
        output.Should().Contain("Answered: skip: area skipped\nSession is not set up now");
    }

    [Fact]
    public async Task D_ShowsTheIdAndRefs_AndHidesThemAgain()
    {
        await RunAsync(Reports("details"), NewRun() + "\nddq");

        output.Split("\n\nid: session.a\nrefs: #1\n").Should().HaveCount(2);
    }

    [Fact]
    public async Task D_OnAVisit_ShowsTheAnswersFilesAndBuild()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("details-visit"), NewRun() + $"\nr\nftorn\n{file}\n\nbdbdq");

        var phone = Path.Combine(Reports("details-visit"), "phone");
        var stem = Path.Combine(phone, Stem(phone));
        output.Should().Contain($"\n\nid: session.b\nlog: {stem}/session.b.log\nimage: {stem}/session.b-1.png\nbuild: api abc, worker none\n");
    }

    [Fact]
    public async Task D_OnAnAnythingElseFinding_ShowsItsFiles()
    {
        await RunAsync(Reports("details-else"), NewRun() + "\nr\n\nfmore\n\nbdq");

        output.Should().Contain("\n\nid: session.anything-else\nlog: ").And.Contain("/session.anything-else-1.log\nbuild: api abc, worker none\n");
    }

    [Fact]
    public async Task AVisitOfAnotherStep_ShowsItsLinksAgain()
    {
        Variant(c => c.StepsOf("session")[0]!["do"] = "Open `burst`.");

        await RunAsync(Reports("visit-links"), NewRun() + "\nr\nbq");

        testbed.Calls.Count(call => call == "links burst").Should().Be(2);
        Last(output, "Answered: ok").Should().StartWith("Answered: ok\nlinks to burst\nEnter ok");
    }

    [Fact]
    public async Task AVisitToACommandsCheck_CanRunItAgain()
    {
        await RunAsync(Reports("visit-run"), NewRun() + "\nr\nbrsq\nq");

        testbed.Changes.Should().Be("fast,expire-session mira,expire-session mira,normal,unlock");
        Answers(NewReport("visit-run")).Should().Be("session.a skip");
    }

    [Fact]
    public async Task TheTimeLeft_IsTheRunsOwnPaceTimesWhatIsLeft()
    {
        const string slow = /*lang=json,strict*/ """{"id":"session.a","area":"session","answer":"ok","shownAt":"2026-01-01T00:00:00Z","answeredAt":"2026-01-01T00:20:30Z"}""";
        await UnfinishedAsync("pace", results: slow);

        await RunAsync(Reports("pace"), Resume() + "\n\nq");

        output.Should().Contain("1 ok, 0 finding, 0 skip · about 1 h 2 min left\n").And.Contain("2 ok, 0 finding, 0 skip · about 21 min left\n");
    }

    [Fact]
    public async Task WithEverythingAnswered_NoTimeIsLeft()
    {
        await RunAsync(Reports("pace-end"), NewRun(areas: "2") + "\n\n\nq");

        output.Should().Contain("████████████████████  2 ok, 0 finding, 0 skip\n");
    }

    [Fact]
    public async Task AFailedResetOfAnArea_IsSaidInTheNextView()
    {
        testbed.Failing.Add("normal");

        await RunAsync(Reports("reset-notice"), NewRun() + "\nr\n\n\nq");

        output.Should().Contain("\n\nthe reset [\"normal\"] failed\nHome (area 2 of 2)\n");
    }

    private static void LeaveSessionToTheLaptop(ChecklistFiles files)
    {
        var step = HandsOnFixture.Step("session.new");
        step["devices"] = new JsonArray("laptop");
        files.Areas["session"]!["steps"] = new JsonArray(step);
    }

    [Fact]
    public async Task AnAreaWhoseChecksAreGone_StillEndsItsAnythingElse()
    {
        await RunAsync(Reports("gone"), NewRun() + "\nr\n\nfmore\n\nq");
        Variant(LeaveSessionToTheLaptop);

        await RunAsync(Reports("gone"), Resume() + "bc\nq");

        output.Should().Contain("Answered: finding F1: more\n").And.Contain("Home (area 1 of 1)");
        Answers(Report(Path.Combine(Reports("gone"), "phone"))).Should().Be("session.anything-else finding,session.a ok,session.b ok");
        Report(Path.Combine(Reports("gone"), "phone"))["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task OnATerminal_EachViewReplacesTheOneBefore_AndAStepsOutputStaysUnderItsView()
    {
        display = new Display(new Ink(false), () => 40);
        await RunAsync(Reports("painted"), NewRun() + "\nr");

        var screen = new Screen(40);
        screen.Write(output[..output.IndexOf("\nStopped", StringComparison.Ordinal)]);

        screen.Rows.Should().Equal(
            "Session 1/2 · run 1/4",
            "░░░░░░░░░░░░░░░░░░░░  0 ok, 0 finding, 0",
            "                      skip",
            "",
            "Do   Do A.",
            "     r runs: scripts/testbed.sh",
            "     expire-session mira",
            "",
            "See  ▸ Check A.  blocking",
            "$ scripts/testbed.sh fast",
            "r run  s skip  a areas  d details",
            "q stop> r",
            "  $ scripts/testbed.sh expire-session mi",
            "ra",
            "expired 1 of mira's sessions",
            "Enter ok  f finding  s skip  r run again",
            "a areas  d details  q stop>");
    }

    [Fact]
    public async Task OnATerminal_WhatTheSetupsPrinted_StandsUnderTheStepTheySetUp()
    {
        display = new Display(new Ink(false), () => 80);
        Variant(c =>
        {
            c.Areas["session"]!["setup"] = JsonNode.Parse("""[["expire-session", "alice"]]""");
            c.StepsOf("session")[0]!["setup"] = JsonNode.Parse("""[["expire-session", "nora"]]""");
        });

        await RunAsync(Reports("setup-shown"), NewRun() + "\ndr");
        ShownLast().Should().ContainInOrder(
            "See  ▸ Check A.  blocking",
            "$ scripts/testbed.sh expire-session alice",
            "expired 1 of alice's sessions",
            "$ scripts/testbed.sh expire-session nora",
            "expired 1 of nora's sessions",
            "expired 1 of mira's sessions");

        await RunAsync(Reports("setup-gone"), NewRun() + "\nr\n");
        ShownLast().Should().Contain("See  ▸ Check B.").And.NotContain(row => row.StartsWith("expired", StringComparison.Ordinal));
    }

    private IReadOnlyList<string> ShownLast()
    {
        var screen = new Screen(80);
        screen.Write(output[..output.IndexOf("\nStopped", StringComparison.Ordinal)]);
        return [.. screen.Rows];
    }

    [Fact]
    public async Task Q_AfterAResumesPreflight_StopsTheRun_AndSaysHowToResume()
    {
        await RunAsync(Reports("resume-read"), NewRun() + "q");

        await RunAsync(Reports("resume-read"), $"{Phone}\n1\n\nq");

        output.Should().Contain("Enter go on  q stop> q\n\nStopped. Run scripts/hands-on.sh again to resume ").And.NotContain("Session (area");
    }

    [Theory]
    [InlineData("b")]
    [InlineData("aF1\n")]
    [InlineData("a1\n2\n")]
    public async Task AnAnswerWhoseCheckIsGone_IsShownAsItWasRecorded(string keys)
    {
        await RunAsync(Reports("left"), NewRun() + "\nrftorn\n\nq");
        Variant(c => c.StepsOf("session").RemoveAt(0));

        await RunAsync(Reports("left"), Resume() + keys + "dq");

        output.Should().Contain("\nSession · no longer asked\n")
            .And.Contain("\nDo   Do A.\n\nSee  ▸ Check A.  blocking\n\nAnswered: finding F1: torn\n")
            .And.Contain("\nid: session.a\nrefs: #1\n");
    }

    [Fact]
    public async Task AnAnswerWhoseCheckIsGone_IsListedAfterTheOthers_AndCountsForNoCheck()
    {
        await RunAsync(Reports("left-list"), NewRun() + "\nr\n\nfmore\n\nq");
        Variant(c => c.StepsOf("session").RemoveAt(0));

        await RunAsync(Reports("left-list"), Resume() + "a1\nq");

        output.Should().Contain("\n  1  Session  1 of 1\n")
            .And.Contain("\n  1  Check B.  ok\n  2  Anything else?  finding F1: more\n  3  Check A.  ok\n")
            .And.NotContain("\n  3  session", "an area the run still asks has one section");
    }

    [Fact]
    public async Task AnAnswerWhoseCheckIsGone_CanBeChanged()
    {
        await RunAsync(Reports("left-change"), NewRun() + "\nr\nq");
        Variant(c => c.StepsOf("session").RemoveAt(0));

        await RunAsync(Reports("left-change"), Resume() + "bftorn\n\nq");

        var result = Report(Path.Combine(Reports("left-change"), "phone"))["results"]!.AsArray().Should().ContainSingle().Which!;
        Without(result, "shownAt", "log", "knobs", "build", "answeredAt").Should().Be(
            /*lang=json,strict*/ """{"id":"session.a","area":"session","do":"Do A.","see":"Check A.","blocking":true,"refs":["#1"],"answer":"finding","finding":"torn","number":1}""");
    }

    [Theory]
    [InlineData("dark", "Dark appearance, Home")]
    [InlineData("gone", "Home")]
    public async Task AnAnswerUnderACondition_IsListedUnderIt_OrInItsAreaWhenTheConditionIsGone(string needs, string section)
    {
        Variant(c => c.StepsOf("home").Add(HandsOnFixture.Step("home.dark", needs: "dark")));
        await UnfinishedAsync("left-condition", results: $$"""{"id":"home.old","area":"home","do":"Do old.","see":"Old.","needs":"{{needs}}","answer":"ok","answeredAt":"2026-01-01T00:01:00Z"}""");

        await RunAsync(Reports("left-condition"), Resume() + "bfpale\n\nq");

        output.Should().Contain($"\n{section} · no longer asked\n");
        ((string)Report(Path.Combine(Reports("left-condition"), "phone"))["results"]![0]!["needs"]!).Should().Be(needs);
    }

    [Fact]
    public async Task AnswersWhoseAreaIsGone_AreListedInASectionOfTheirOwn_AfterTheOthers()
    {
        const string lost = /*lang=json,strict*/ """{"id":"lost.a","area":"lost","do":"Do lost.","see":"Lost.","answer":"ok","answeredAt":"2026-01-01T00:01:00Z"}""";
        const string more = /*lang=json,strict*/ """{"id":"lost.anything-else","area":"lost","do":"Tap.","see":"Anything else?","answer":"finding","finding":"odd","number":1,"answeredAt":"2026-01-01T00:02:00Z"}""";
        await UnfinishedAsync("left-area", results: $"{more},{lost}");

        await RunAsync(Reports("left-area"), Resume() + "a3\n1\nbq");

        output.Should().Contain("\n  2  Home  0 of 2\n  3  lost  0 of 0\n     finding F1: odd\n")
            .And.Contain("\n  1  Anything else?  finding F1: odd\n  2  Lost.  ok\n")
            .And.Contain("\nlost · no longer asked\n");
    }

    [Fact]
    public async Task Ink_ColoursWhatEachPartIs()
    {
        display = new Display(new Ink(true), null);

        await RunAsync(Reports("ink"), NewRun() + "\nr\nsno\nftorn\n\n\na1\n\n\nq");

        output.Should().Contain("\n\u001b[1mSession 1/2 · run 1/4\u001b[0m\n\u001b[2m░░░░░░░░░░░░░░░░░░░░\u001b[0m  0 ok")
            .And.Contain("Check A.  \u001b[33mblocking\u001b[0m\n")
            .And.Contain("\u001b[1mEnter\u001b[0m ok  \u001b[1mf\u001b[0m finding")
            .And.Contain("Check A.  \u001b[32mok\u001b[0m\n").And.Contain("Check B.  \u001b[2mskip\u001b[0m: no\n").And.Contain("Anything else?  \u001b[31mfinding\u001b[0m F1: torn\n");
    }

    [Fact]
    public async Task ASkipWithoutAReason_CanBeGivenOne()
    {
        await RunAsync(Reports("skip-reason"), NewRun() + "\ns\nbslate\nq");

        ((string)ResultOf(NewReport("skip-reason"), "session.a")["reason"]!).Should().Be("late");
    }

    [Fact]
    public async Task TheOverviewOfAPass_ListsAnAreasAnythingElse_OnlyUnderTheArea()
    {
        Variant(AddConditions);

        await RunAsync(Reports("pass-overview"), NewRun(areas: "2") + "\n\n\nfmore\n\n\na\nq");

        output.Should().Contain("  1  Home  2 of 2\n     finding F1: more\n  2  Reduce Motion, Home  0 of 1\n  3  Dark appearance, Home  0 of 1\nArea, or");
    }

    [Fact]
    public async Task AnAreaAskedOnlyInAPass_IsListedOnlyThere()
    {
        Variant(c => c.Areas["home"]!["steps"] = new JsonArray(
            HandsOnFixture.Step("home.cut", "Do cut.", "Cut.", "reduce-motion"), HandsOnFixture.Step("home.cut2", "Do cut two.", "Cut two.", "reduce-motion")));

        await RunAsync(Reports("pass-only"), NewRun(areas: "2") + "\n\n\na\nq");

        output.Should().Contain("\n\n  1  Reduce Motion, Home  1 of 2\nArea, or");
    }

    [Fact]
    public async Task AFindingWithoutALog_TakesAnImage_InAFolderOfItsOwn()
    {
        var file = await DroppedAsync("a.png");
        await UnfinishedAsync("no-log", results: /*lang=json,strict*/ """{"id":"session.a","area":"session","blocking":true,"answer":"finding","finding":"torn","number":1,"answeredAt":"2026-01-01T00:05:00Z"}""");

        await RunAsync(Reports("no-log"), Resume() + $"bf\n{file}\n\nq");

        ResultOf(Report(Path.Combine(Reports("no-log"), "phone")), "session.a")["images"]!.ToJsonString().Should().Be("""["20260101T000000Z/session.a-1.png"]""");
    }

    [Fact]
    public async Task AnImageAddedToAnAnythingElseFinding_IsNamedForItsLog()
    {
        var file = await DroppedAsync("a.png");

        await RunAsync(Reports("else-image"), NewRun() + $"\nr\n\nfmore\n\nbf\n{file}\n\nq");

        FilesOf(Path.Combine(Reports("else-image"), "phone")).Should().Equal("session.a.log", "session.anything-else-1-1.png", "session.anything-else-1.log");
    }

    [Fact]
    public async Task ARunWhoseEveryCheckIsGone_StillShowsItsAnythingElse()
    {
        await RunAsync(Reports("all-gone"), NewRun(areas: "1") + "\nr\n\nq");
        Variant(LeaveSessionToTheLaptop);

        (await RunAsync(Reports("all-gone"), Resume() + "\n")).Should().Be(0);

        output.Should().Contain("\nSession\n░░░░░░░░░░░░░░░░░░░░  2 ok, 0 finding, 0 skip\n");
    }

    [Theory]
    [InlineData("19:40", "59 min")]
    [InlineData("20:00", "1 h 0 min")]
    public async Task AnHourLeft_IsSaidInHours(string took, string left)
    {
        await UnfinishedAsync("pace-hour", results: $$"""{"id":"session.a","area":"session","answer":"ok","shownAt":"2026-01-01T00:00:00Z","answeredAt":"2026-01-01T00:{{took}}Z"}""");

        await RunAsync(Reports("pace-hour"), Resume() + "q");

        output.Should().Contain($" · about {left} left\n");
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, Dispatched.SignalCode)]
    public async Task ANoticeNoViewShowed_IsSaidWhenTheRunIsStopped(bool signalled, int code)
    {
        Variant(c => c.StepsOf("session")[1]!["setup"] = JsonNode.Parse("""[["delete"]]"""));
        testbed.Failing.Add("delete");
        using var stop = new CancellationTokenSource();
        Action end = signalled ? stop.Cancel : () => { };

        (await RunSignalledAsync(Reports("stop-notice"), null, stop.Token, NewRun() + "\nr", Fails("status"), "\n", end, "q")).Should().Be(code);

        output.Should().Contain("\nthe testbed's status could not be read; recorded without its knobs and build\n");
    }

    [Theory]
    [InlineData("1")]
    [InlineData("F1")]
    [InlineData("f1")]
    public async Task ARepeatedFinding_IsPickedByItsNumberOrName_AndNoOtherLine(string typed)
    {
        await RunAsync(Reports("same-name"), NewRun() + $"\nrftorn\n\n=FF1\nF\n2\n{typed}\nq");

        ((int)ResultOf(NewReport("same-name"), "session.b")["sameAs"]!).Should().Be(1);
        output.Split("Same as which finding (its number)? ").Should().HaveCount(5, "FF1, F and 2 name none");
    }
}
