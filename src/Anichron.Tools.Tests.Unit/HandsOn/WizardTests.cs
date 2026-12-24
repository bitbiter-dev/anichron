using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;
using static Anichron.Tools.Tests.Unit.HandsOn.ScriptedKeys;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class WizardTests : IAsyncDisposable
{
    /// <summary>The device, no baseline, the scope, the areas and the versions of a new run on the phone, all checks in every area.</summary>
    private const string NewRun = "1\ns2\n\niOS\nSafari\n";

    /// <summary>The device, its newest unfinished run, and Enter to resume it.</summary>
    private const string Resume = "1\n1\n\n";

    private readonly ScratchDirectory work = new(Path.GetTempPath(), "hands-on-");
    private readonly string root;
    private readonly FakeTestbed testbed = new();
    private readonly Timeline timeline = new();
    private readonly FakeHandsOnGit git = new();
    private string checks;
    private string output = "";

    public WizardTests()
    {
        root = Path.GetFullPath(work.Path);
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero));
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        checks = Path.Combine(root, "checks.json");
        File.WriteAllText(checks, HandsOnFixture.Text);
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        work.Dispose();
    }

    private string Reports(string name) => Path.Combine(root, name);

    private Wizard Wizard(string reports, IKeys keys, TextWriter writer, string? tick = null)
    {
        var clock = timeline.Clock;
        return new Wizard(new HandsOnSettings(checks, reports, tick), new WizardSeams(keys, writer, new PrefixedWriter(writer, "hands-on: "), testbed, git, clock));
    }

    private async Task<int> RunAsync(string reports, params object[] keys)
    {
        testbed.Calls.Clear();
        git.Calls.Clear();
        await using var writer = new StringWriter();
        var status = await Dispatched.RunAsync("hands-on", Wizard(reports, new ScriptedKeys(keys), writer).RunAsync, writer, CancellationToken.None);
        output = writer.ToString();
        return status;
    }

    private static string Read(string path) => File.ReadAllText(path);

    private static string ReportFile(string folder) => Directory.GetFiles(folder, "*.json").Single();

    private static JsonNode Report(string folder) => JsonNode.Parse(Read(ReportFile(folder)))!;

    private Task FinishedAsync(string name, string results, string day = "01")
        => WriteReportAsync(name, $"202601{day}T000000Z", $$"""{"device":"phone","finished":"2026-01-{{day}}T00:10:00Z","results":[{{results}}]}""");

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

    private void Variant(Action<JsonNode> change)
    {
        var changed = HandsOnFixture.Checks();
        change(changed);
        checks = Path.Combine(root, "variant.json");
        File.WriteAllText(checks, changed.ToJsonString());
    }

    [Fact]
    public async Task ARunOnThePhone_AsksEveryCheck_AndWritesTheReport()
    {
        var status = await RunAsync(
            Reports("all"),
            "1\ns2\n\niOS 26.1\nSafari 26.1\n\nriseen A\nexpected A\n\ns\nna remark\n\n\n\niseen H\nexpected H\n\nnfine\n\n\n");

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
            $$"""{"id":"session.a","area":"session","text":"Check A","blocking":true,"refs":["#1"],"answer":"issue","seen":"seen A","expected":"expected A","log":"{{stem}}/session.a.log"}""");
        Without(results[2], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.b","area":"session","text":"Check B","blocking":false,"refs":[],"answer":"skip","log":"{{stem}}/session.b.log"}""");
        Without(results[3], "knobs", "build", "answeredAt", "shownAt").Should().Be(
            $$"""{"id":"session.anything-else","area":"session","text":"Anything else?","blocking":false,"refs":[],"answer":"note","note":"a remark","log":"{{stem}}/session.anything-else-1.log"}""");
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
            .And.Contain("r runs: scripts/testbed.sh expire-session mira\nr run  s skip  q stop> r")
            .And.Contain("expired 1 of mira's sessions\nEnter ok  i issue  s skip  n note  r run again  q stop> i")
            .And.Contain("Enter ok  i issue  s skip  n note  t timer  u undo  q stop>")
            .And.Contain("Tap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop>")
            .And.Contain("i\nWhat did you see? What did you expect? Images (drag them in, Enter when done; they move beside the report)? ")
            .And.EndWith(
                $"\nReport: {Path.Combine(phone, stem)}.json\n"
                + "Answers: 0 ok, 2 issue, 2 note, 1 skip\n"
                + "Blocking issues: session.a\n"
                + $"Turn it into issues with:\n/hands-on-report {Path.Combine(phone, stem)}.json\n");
        output.Split("Tap around: Sign in and out.").Should().HaveCount(2, "the area's tap-around is said once, however many notes follow it");
        output.Should().Contain("Areas (numbers, Enter for all)? OS and version? Browser and version (or the app)? ")
            .And.Contain("session.b\nCheck B\nEnter ok  i issue  s skip  n note  t timer  u undo  q stop> s\nWhy (optional)? \nTap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop> n\nNote: ");
    }

    [Fact]
    public async Task TheReport_IsIndentedJson_KeepingTextAsTyped()
    {
        await RunAsync(Reports("text"), "1\ns2\n\niOS <26> \"é\"\nSafari & co\nq");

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

        await RunAsync(Reports("no-revision"), "1\nss2\n\niOS\nSafari\nq");

        output.Should().Contain($"A newer build arrived:\n{said}\n");
    }

    [Fact]
    public async Task ABlockingRunOnTheLaptop_AsksOnlyItsBlockingChecks()
    {
        (await RunAsync(Reports("blocking"), "2\ns1\n\nmacOS 26\nFirefox 140\n\nr\n\n\n")).Should().Be(0);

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
        await RunAsync(Reports("blocking-o"), "2\ns1\n\nmacOS 26\nFirefox 140\n\nroq");

        Answers(Report(Path.Combine(Reports("blocking-o"), "laptop"))).Should().BeEmpty();
    }

    [Fact]
    public async Task SinceTheLastReport_AsksIssuesSkipsAndNewChecks()
    {
        await FinishedAsync("since", """{"id":"session.a","text":"Check A","answer":"issue"},{"id":"session.b","text":"Check B","answer":"skip"},{"id":"home.a","text":"Home A","answer":"ok"}""");
        await FinishedAsync("since", """{"id":"session.a","text":"Check A","answer":"ok"},{"id":"home.a","text":"Home A","answer":"issue"},{"id":"home.anything-else","text":"Anything else?","answer":"note"}""", day: "02");
        await File.WriteAllTextAsync(Path.Combine(Reports("since"), "phone", "notes.txt"), "not a report", TestContext.Current.CancellationToken);

        (await RunAsync(Reports("since"), "1\ns3\n\niOS\nSafari\n\n\n\n\n\n\n\n")).Should().Be(0);

        var doc = NewReport("since");
        string.Join(',', doc["results"]!.AsArray().Select(r => (string)r!["id"]!)).Should().Be("session.b,home.a,home.b");
        output.Should().Contain("[Home 2/2 · run 3/3] home.b");
        string.Join(',', testbed.Calls.Where(c => c is "status" or "pull").Take(3)).Should().Be("status,pull,status");
        output.Should().NotContain("Enter reload");
        git.Calls.Should().BeEmpty("with no revision to compare, git is asked nothing");
    }

    [Fact]
    public async Task SinceTheLastReport_AsksACheckRewrittenSinceItsLatestAnswer()
    {
        await FinishedAsync("rewritten", """{"id":"session.a","text":"Check A","answer":"ok"},{"id":"session.b","text":"check b","answer":"ok"},{"id":"home.a","text":"Home A, before","answer":"note"},{"id":"home.b","text":"Home B, before","answer":"ok"}""");
        await FinishedAsync("rewritten", /*lang=json,strict*/ """{"id":"home.b","text":"Home B","answer":"note"}""", day: "02");

        (await RunAsync(Reports("rewritten"), "1\ns3\n\niOS\nSafari\n\n\n\n\n\n\n")).Should().Be(0);

        var doc = NewReport("rewritten");
        Answers(doc).Should().Be("session.b ok,home.a ok", "a check is compared with the text of its latest answer, whatever that answer is");
    }

    [Fact]
    public async Task ACheckRewrittenWhileItsRunIsStopped_IsAskedByTheNextRun_NotTheResumedOne()
    {
        await FinishedAsync("rewritten-stopped", """{"id":"session.a","text":"Check A","answer":"ok"},{"id":"session.b","text":"Check B","answer":"ok"}""");
        await RunAsync(Reports("rewritten-stopped"), "1\ns3\n1\niOS\nSafari\n\n\nq");
        Variant(c => c["areas"]![1]!["checks"]![0]!["text"] = "Home A, rewritten");

        (await RunAsync(Reports("rewritten-stopped"), Resume + "\n\n\n")).Should().Be(0);

        output.Should().Contain("(since-last; home)").And.Contain("] home.b").And.NotContain("] home.a");
        await RunAsync(Reports("rewritten-stopped"), "1\ns3\n\niOS\nSafari\n\nq");
        output.Should().Contain("[Home 1/1 · run 1/1] home.a\nHome A, rewritten\n");
    }

    [Fact]
    public async Task TheScopes_AreOfferedInOrder()
    {
        await RunAsync(Reports("scopes"), "1\nsq");

        output.Should().Contain("\n  1 blocking checks only\n  2 all checks\n  3 since the last report: issues, skips, new and rewritten checks\nScope? ");
    }

    [Fact]
    public async Task ANewRun_ListsTheAreasItCanAsk_AndEnterTakesThemAll()
    {
        await RunAsync(Reports("areas-all"), "1\ns2\n\niOS\nSafari\nq");

        output.Should().Contain("\nScope?   1 Session\n  2 Home\nAreas (numbers, Enter for all)? OS and version? ")
            .And.Contain("== Session (area 1 of 2) ==");
        Report(Path.Combine(Reports("areas-all"), "phone")).AsObject().ContainsKey("areas").Should().BeFalse("a report over every area names none");
    }

    [Fact]
    public async Task ARunWithPickedAreas_AsksOnlyThose_AndRecordsNothingForTheOthers()
    {
        (await RunAsync(Reports("areas-picked"), "1\ns2\n2\niOS\nSafari\n\n\n\n\n")).Should().Be(0);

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
        await RunAsync(Reports("areas-order"), "1\ns2\n 2  1 2\niOS\nSafari\nq");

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
        await RunAsync(Reports("areas-wrong"), $"1\ns2\n{wrong}\n2\niOS\nSafari\nq");

        output.Should().Contain("Areas (numbers, Enter for all)? Areas (numbers, Enter for all)? OS and version?");
        Report(Path.Combine(Reports("areas-wrong"), "phone"))["areas"]!.ToJsonString().Should().Be("""["home"]""");
    }

    [Fact]
    public async Task TheAreasPrompt_ListsOnlyAreasTheDeviceAndScopeAsk()
    {
        await RunAsync(Reports("areas-blocking"), "2\ns1\n2\n\nmacOS\nFirefox\nq");

        output.Should().Contain("Scope?   1 Session\nAreas (numbers, Enter for all)? Areas (numbers, Enter for all)? OS and version?");
    }

    [Fact]
    public async Task PickedAreas_NarrowTheScope()
    {
        await FinishedAsync("areas-since", """{"id":"session.a","text":"Check A","answer":"ok"},{"id":"session.b","text":"Check B","answer":"skip"},{"id":"home.a","text":"Home A","answer":"issue"},{"id":"home.b","text":"Home B","answer":"ok"}""");

        (await RunAsync(Reports("areas-since"), "1\ns3\n2\niOS\nSafari\n\n\n\n")).Should().Be(0);

        Answers(NewReport("areas-since")).Should().Be("home.a ok");
    }

    [Fact]
    public async Task ARunWithNothingToAsk_SkipsTheAreasPrompt()
    {
        await FinishedAsync("areas-none", """{"id":"session.a","text":"Check A","answer":"ok"},{"id":"session.b","text":"Check B","answer":"ok"},{"id":"home.a","text":"Home A","answer":"ok"},{"id":"home.b","text":"Home B","answer":"ok"}""");

        (await RunAsync(Reports("areas-none"), "1\ns3\niOS\nSafari\n")).Should().Be(0);

        output.Should().Contain("Scope? OS and version?");
        NewReport("areas-none")["finished"].Should().NotBeNull();
    }

    [Fact]
    public async Task AResumedRun_KeepsItsAreas_AndAsksNoAreaQuestion()
    {
        await RunAsync(Reports("areas-resume"), "1\ns2\n2\niOS\nSafari\n\n\nq");

        (await RunAsync(Reports("areas-resume"), Resume + "\n\n\n")).Should().Be(0);

        var phone = Path.Combine(Reports("areas-resume"), "phone");
        output.Should().Contain($"Resuming {Path.Combine(phone, Stem(phone))}.json (all; home).\n").And.NotContain("Areas (numbers").And.NotContain("== Session");
        Answers(Report(phone)).Should().Be("home.a ok,home.b ok");
    }

    [Fact]
    public async Task AResumedRun_NamesEachOfItsAreas()
    {
        await RunAsync(Reports("areas-named"), "1\ns1\n1 2\niOS\nSafari\nq");

        await RunAsync(Reports("areas-named"), Resume + "q");

        output.Should().Contain(" (blocking; session, home).\n");
    }

    [Fact]
    public async Task AResumedRunOverAllAreas_NamesOnlyItsScope()
    {
        await RunAsync(Reports("areas-absent"), NewRun + "q");

        await RunAsync(Reports("areas-absent"), Resume + "q");

        output.Should().Contain(".json (all).\n");
    }

    [Fact]
    public async Task AResumedReportWithAnUnknownArea_StopsTheRun()
    {
        var file = await WriteReportAsync("unknown-area", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","areas":["home","gone"],"build":null,"finished":null,"results":[]}
            """);

        (await RunAsync(Reports("unknown-area"), Resume)).Should().Be(1);

        output.Should().EndWith($"q stop> \nhands-on: {file} has an unknown area: gone\n");
    }

    [Fact]
    public async Task TheMenu_CountsOnlyTheChecksOfARunsPickedAreas()
    {
        await RunAsync(Reports("areas-menu"), "1\ns2\n2\niOS\nSafari\n\n\nq");

        await RunAsync(Reports("areas-menu"), "1\n");

        output.Should().Contain(", all checks: 1 of 2 answered, ");
    }

    [Fact]
    public async Task AResumedReportWithAnUnknownScope_StopsTheRun()
    {
        var file = await WriteReportAsync("unknown-scope", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"every","build":null,"finished":null,"results":[]}
            """);

        (await RunAsync(Reports("unknown-scope"), Resume)).Should().Be(1);

        output.Should().EndWith($"Enter resume  a abandon  b back  q stop> \nhands-on: {file} has an unknown scope: every\n");
    }

    [Fact]
    public async Task SinceTheLastReport_CountsOnlyFinishedReports()
    {
        await WriteReportAsync("since-unfinished", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","build":null,"finished":null,"results":[{"id":"session.a","area":"session","text":"Check A","answer":"ok"}]}
            """);
        await WriteReportAsync("since-unfinished", "20260102T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"since-last","build":null,"finished":null,"results":[]}
            """);

        await RunAsync(Reports("since-unfinished"), Resume + "\nq");

        output.Should().Contain("Resuming ").And.Contain("[Session 1/2 · run 1/4] session.a");
    }

    [Fact]
    public async Task UnfinishedRuns_AreListedNewestFirst_WithTheirCountsStartAndBuild()
    {
        await WriteReportAsync("menu", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","finished":"2026-01-01T00:10:00Z","results":[{"id":"session.a","text":"Check A","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"},{"id":"session.b","text":"Check B","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"},{"id":"home.a","text":"Home A","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"}]}
            """);
        await WriteReportAsync("menu", "20260102T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"every","started":"2026-01-02T00:00:00Z","build":null,"finished":null,"results":[{"id":"session.a","answer":"ok"}]}
            """);
        await WriteReportAsync("menu", "20260103T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"since-last","started":"2026-01-03T00:00:00Z","build":{"api":{"image":"api:edge","revision":null},"worker":null},"finished":null,"results":[{"id":"home.b","answer":"ok"}]}
            """);
        await WriteReportAsync("menu", "20260104T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"blocking","started":"2026-01-04T00:00:00Z","build":{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"1234567"}},"finished":null,"results":[]}
            """);
        await WriteReportAsync("menu", "20260105T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","started":"2026-01-05T00:00:00Z","build":{"api":{"image":"api:edge","revision":"62ded76abcdef"},"worker":{"image":"worker:edge","revision":"0123456789"}},"finished":null,"results":[{"id":"session.a","answer":"skip","reason":"area skipped"},{"id":"session.b","answer":"skip","reason":"area skipped"},{"id":"session.gone","answer":"ok"},{"id":"session.anything-else","answer":"note"}]}
            """);

        (await RunAsync(Reports("menu"), "1\n")).Should().Be(0);

        output.Should().EndWith(
            "Device? Unfinished runs:\n"
            + "  1 started 2026-01-05T00:00:00Z, all checks: 2 of 4 answered, api 62ded76, worker 0123456\n"
            + "  2 started 2026-01-04T00:00:00Z, blocking checks only: 0 of 2 answered, api abc, worker 1234567\n"
            + "  3 started 2026-01-03T00:00:00Z, since the last report: issues, skips, new and rewritten checks: 1 of 2 answered, api none, worker none\n"
            + "  4 started 2026-01-02T00:00:00Z, every: unknown scope, api none, worker none\n"
            + "  5 start a new run\n"
            + "Which run? \nStopped.\n");
    }

    [Fact]
    public async Task WithNoUnfinishedRun_NoMenuIsShown()
    {
        await RunAsync(Reports("no-menu"), NewRun + "s\n\n\n\n");

        await RunAsync(Reports("no-menu"), "1\nq");

        output.Should().Contain("Device? Pulling the latest build:\n").And.NotContain("Unfinished runs");
    }

    [Fact]
    public async Task AnOlderUnfinishedRun_CanBeResumed()
    {
        await RunAsync(Reports("older"), NewRun + "\nr\nq");
        var older = ReportFile(Path.Combine(Reports("older"), "phone"));
        await RunAsync(Reports("older"), "1\n2\ns1\n\niOS\nSafari\nq");

        await RunAsync(Reports("older"), "1\n2\n\nq");

        output.Should().Contain($"Enter resume  a abandon  b back  q stop> \nResuming {older} (all).\n").And.Contain("== Session (area 1 of 2) ==");
    }

    [Fact]
    public async Task ANewRun_LeavesTheUnfinishedOneAsItIs()
    {
        var reports = Reports("start-new");
        await RunAsync(reports, NewRun + "\nr\nq");
        var file = ReportFile(Path.Combine(reports, "phone"));
        var before = Read(file);

        await RunAsync(reports, "1\n2\ns1\n\niOS\nSafari\nq");

        Read(file).Should().Be(before);
        output.Should().Contain("Which run? Pulling the latest build:\n");
        var started = Directory.GetFiles(Path.Combine(reports, "phone"), "*.json").Single(other => other != file);
        ((string)JsonNode.Parse(Read(started))!["scope"]!).Should().Be("blocking");
    }

    [Fact]
    public async Task B_ShowsTheMenuAgain_AndQStops()
    {
        await RunAsync(Reports("back"), NewRun + "q");
        var file = ReportFile(Path.Combine(Reports("back"), "phone"));
        var before = Read(file);

        (await RunAsync(Reports("back"), "1\n1\nb1\nq")).Should().Be(0);

        output.Split("Unfinished runs:\n").Should().HaveCount(3);
        output.Should().EndWith("Enter resume  a abandon  b back  q stop> q\n\nStopped.\n");
        Read(file).Should().Be(before);
    }

    [Fact]
    public async Task AnAbandonedRun_IsMarkedFinished_WithNothingElseChanged_AndANewRunStarts()
    {
        var reports = Reports("abandon");
        await RunAsync(reports, NewRun + "\nr\nq");
        var file = ReportFile(Path.Combine(reports, "phone"));
        var before = JsonNode.Parse(Read(file))!;

        await RunAsync(reports, "1\n1\na");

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
        await WriteReportAsync("left", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","started":"2026-01-01T00:00:00Z","build":null,"finished":null,"results":[]}
            """);
        var unknown = await WriteReportAsync("left", "20260102T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"every","started":"2026-01-02T00:00:00Z","build":null,"finished":null,"results":[]}
            """);

        await RunAsync(Reports("left"), "1\n1\na");

        output.Should().EndWith(
            $"Abandoned {unknown}.\nUnfinished runs:\n"
            + "  1 started 2026-01-01T00:00:00Z, all checks: 0 of 4 answered, api none, worker none\n"
            + "  2 start a new run\nWhich run? \nStopped.\n");
    }

    [Fact]
    public async Task SinceTheLastReport_TakesAnAbandonedRunsAnswers_AndKeepsEarlierOnesForTheRest()
    {
        await WriteReportAsync("since-abandoned", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","finished":"2026-01-01T00:10:00Z","results":[{"id":"session.a","text":"Check A","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"},{"id":"session.b","text":"Check B","answer":"ok","answeredAt":"2026-01-01T00:05:00Z"},{"id":"home.a","text":"Home A","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"}]}
            """);
        await WriteReportAsync("since-abandoned", "20260102T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"all","started":"2026-01-02T00:00:00Z","build":null,"finished":null,"results":[{"id":"session.a","area":"session","text":"Check A","answer":"ok","answeredAt":"2026-01-02T00:05:00Z"}]}
            """);

        await RunAsync(Reports("since-abandoned"), "1\n1\nas3\n\niOS\nSafari\n\n\nq");

        output.Should().Contain("Scope?   1 Home\nAreas (numbers", "the areas offered count the run just abandoned")
            .And.NotContain("== Session").And.Contain("[Home 1/2 · run 1/2] home.a").And.Contain("[Home 2/2 · run 2/2] home.b");
    }

    [Fact]
    public async Task SinceTheLastReport_TakesTheLatestAnswer_NotTheLatestStartedReports()
    {
        await WriteReportAsync("since-answered", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","finished":"2026-01-03T00:10:00Z","results":[{"id":"session.a","text":"Check A","answer":"ok","answeredAt":"2026-01-03T00:05:00Z"},{"id":"session.b","text":"Check B","answer":"issue","answeredAt":"2026-01-01T00:05:00Z"}]}
            """);
        await WriteReportAsync("since-answered", "20260102T000000Z", /*lang=json,strict*/ """
            {"device":"phone","finished":"2026-01-02T00:10:00Z","results":[{"id":"session.a","text":"Check A","answer":"issue","answeredAt":"2026-01-02T00:05:00Z"},{"id":"session.b","text":"Check B","answer":"ok","answeredAt":"2026-01-02T00:05:00Z"},{"id":"home.a","text":"Home A","answer":"ok","answeredAt":"2026-01-02T00:05:00Z"}]}
            """);

        await RunAsync(Reports("since-answered"), "1\ns3\n\niOS\nSafari\n\nq");

        output.Should().NotContain("== Session").And.Contain("[Home 1/1 · run 1/1] home.b");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"api":null,"worker":{"image":"worker:edge"}}""", "API isn't")]
    [InlineData(/*lang=json,strict*/ """{"api":{"image":"api:edge"},"worker":null}""", "Worker isn't")]
    [InlineData(/*lang=json,strict*/ """{"api":null,"worker":null}""", "API and Worker aren't")]
    [InlineData("null", "API and Worker aren't")]
    public async Task AStoppedTestbed_StopsTheRun_BeforeThePull(string build, string said)
    {
        testbed.Build = build;

        (await RunAsync(Reports("stopped"), NewRun)).Should().Be(1);

        output.Should().EndWith($"Device? hands-on: the testbed's {said} running: run scripts/testbed.sh first (a branch run with its DEVICE_API_IMAGE)\n");
        testbed.Calls.Should().Equal("status");
        Directory.Exists(Reports("stopped")).Should().BeFalse("a stop before the first check leaves no report");
    }

    [Fact]
    public async Task AStoppedTestbed_StopsAResume_AndLeavesTheReport()
    {
        var reports = Reports("resume-stopped");
        await RunAsync(reports, NewRun + "q");
        var before = Report(Path.Combine(reports, "phone")).ToJsonString();
        testbed.Build = /*lang=json,strict*/ """{"api":null,"worker":null}""";

        (await RunAsync(reports, Resume)).Should().Be(1);

        output.Should().Contain("the testbed's API and Worker aren't running").And.NotContain("another build");
        Report(Path.Combine(reports, "phone")).ToJsonString().Should().Be(before);
    }

    [Fact]
    public async Task AWorkerGoneAfterTheReload_StopsTheRun()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":null}""";

        (await RunAsync(Reports("reload-stopped"), "1\n\ns")).Should().Be(1);

        testbed.Calls.Should().Equal("status", "pull", "reload", "status");
        output.Should().Contain("the testbed's Worker isn't running");
    }

    [Fact]
    public async Task ANewRun_OpensThePhonesWayIn_BeforeTheScope()
    {
        await RunAsync(Reports("phone-new"), NewRun + "q");

        testbed.Calls.Should().Equal("status", "pull", "status", "phone");
        output.Should().Contain("  $ scripts/testbed.sh phone\n  1 blocking checks only").And.NotContain("fast mode");
    }

    [Fact]
    public async Task AResume_OpensThePhonesWayIn_BeforeItsFirstCheck()
    {
        await RunAsync(Reports("phone-resume"), NewRun + "q");

        await RunAsync(Reports("phone-resume"), Resume + "q");

        testbed.Calls.Should().Equal("status", "phone");
        output.Should().Contain("  $ scripts/testbed.sh phone\n\n== Session");
    }

    [Fact]
    public async Task APhonesWayInThatFails_StopsTheRun()
    {
        testbed.Failing.Add("phone");

        (await RunAsync(Reports("phone-fails"), NewRun)).Should().Be(1);

        output.Should().EndWith("phone failed\nhands-on: the testbed's URL can't be opened\n");
        Directory.Exists(Reports("phone-fails")).Should().BeFalse();
    }

    [Fact]
    public async Task KnobsLeftOn_AreNamed_AndEnterClearsThem()
    {
        testbed.Fast = true;

        await RunAsync(Reports("knobs-new"), "1\ns\n2\n\niOS\nSafari\nq");

        output.Should().Contain("The testbed is still in fast mode: JWT__ACCESSTOKENMINUTES=1\nEnter scripts/testbed.sh normal  s keep fast mode> \n  $ scripts/testbed.sh normal\n  $ scripts/testbed.sh phone\n");
        testbed.Fast.Should().BeFalse();
    }

    [Fact]
    public async Task KnobsLeftOn_AreAllNamed_AndSKeepsThem_OnAResumeToo()
    {
        await RunAsync(Reports("knobs-resume"), NewRun + "q");
        testbed.Fast = true;
        testbed.Knobs["Worker__WorkLeaseSeconds"] = "15";

        await RunAsync(Reports("knobs-resume"), Resume + "sq");

        output.Should().Contain("fast mode: JWT__ACCESSTOKENMINUTES=1, Worker__WorkLeaseSeconds=15\n").And.Contain("keep fast mode> s\n  $ scripts/testbed.sh phone\n");
        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task KnobsThatCannotBeCleared_StopTheRun()
    {
        testbed.Fast = true;
        testbed.Failing.Add("normal");

        (await RunAsync(Reports("knobs-fail"), "1\ns\n")).Should().Be(1);

        output.Should().EndWith("normal failed\nhands-on: fast mode could not be ended\n");
        testbed.Calls.Should().NotContain("phone");
        Directory.Exists(Reports("knobs-fail")).Should().BeFalse();
    }

    [Fact]
    public async Task EachResult_RecordsTheBuildItWasAnsweredOn_AndTheReportItsFirst()
    {
        var reports = Reports("builds");
        await RunAsync(reports, NewRun + "\nr\nq");
        testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(reports, Resume + "\n\nq");
        await RunAsync(reports, Resume + "\ns");

        var doc = Report(Path.Combine(reports, "phone"));
        string.Join(',', doc["results"]!.AsArray().Select(r => $"{r!["id"]} {r["build"]!["api"]!["revision"]}"))
            .Should().Be("session.a abc,session.b later,home.a later,home.b later", "a skipped area's results record it too");
        ((string)doc["build"]!["api"]!["revision"]!).Should().Be("abc");
    }

    [Fact]
    public async Task ANewRun_OffersTheBaseline_AndEnterRunsIt()
    {
        await RunAsync(Reports("baseline"), "1\n\n2\niOS\nSafari\nq");

        testbed.Changes.Should().Be("baseline");
        output.Should().Contain("Pulling the latest build:\nEnter baseline  s skip> \n  $ scripts/testbed.sh baseline\n  $ scripts/testbed.sh phone\n  1 blocking checks only");
    }

    [Fact]
    public async Task AFailedBaseline_IsOfferedAgain()
    {
        testbed.Failing.Add("baseline");

        await RunAsync(Reports("baseline-again"), "1\n\n", () => testbed.Failing.Clear(), "\n2\niOS\nSafari\nq");

        testbed.Changes.Should().Be("baseline,baseline");
        output.Should().Contain("baseline failed\n  the baseline failed\nEnter baseline  s skip> ");
    }

    [Fact]
    public async Task AFailedBaseline_CanBeSkipped()
    {
        testbed.Failing.Add("baseline");

        await RunAsync(Reports("baseline-skip"), "1\n\ns2\niOS\nSafari\nq");

        testbed.Changes.Should().Be("baseline");
        output.Should().Contain("Scope? ");
    }

    [Fact]
    public async Task AResumedRun_OffersNoBaseline()
    {
        await RunAsync(Reports("baseline-resume"), NewRun + "q");
        await RunAsync(Reports("baseline-resume"), "1\n1\n\nq");

        output.Should().Contain("Resuming ").And.NotContain("Enter baseline");
    }

    [Fact]
    public async Task ANewerBuild_IsOffered_AndEnterReloadsOntoIt()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("newer"), "1\n\ns2\n\niOS\nSafari\nq");

        output.Should().Contain("A newer build arrived:\n  api: abc running, new pulled\nEnter reload  s keep current> \n  $ scripts/testbed.sh reload\nEnter baseline  s skip> s\n  $ scripts/testbed.sh phone\n  1 blocking checks only");
        testbed.Changes.Should().Be("reload");
        ((string)Report(Path.Combine(Reports("newer"), "phone"))["build"]!["api"]!["revision"]!).Should().Be("new");
    }

    [Fact]
    public async Task S_KeepsTheRunningBuild()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("keep"), "1\nss2\n\niOS\nSafari\nq");

        testbed.Changes.Should().BeEmpty();
        ((string)Report(Path.Combine(Reports("keep"), "phone"))["build"]!["api"]!["revision"]!).Should().Be("abc");
    }

    [Fact]
    public async Task AFailedReload_StopsTheRun()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"new"},"worker":{"image":"worker:edge","revision":null}}""";
        testbed.Failing.Add("reload");

        (await RunAsync(Reports("reload-fails"), "1\n\n")).Should().Be(1);

        output.Should().Contain("hands-on: the reload failed");
    }

    [Fact]
    public async Task AnApiThePullLeftOut_IsNotCompared()
    {
        testbed.Pulled = /*lang=json,strict*/ """{"api":null,"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(Reports("pr-build"), NewRun + "q");

        output.Should().NotContain("Enter reload");
    }

    [Fact]
    public async Task AFailedPull_IsSaid_AndTheRunGoesOn()
    {
        testbed.Failing.Add("pull");

        await RunAsync(Reports("offline"), NewRun + "q");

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

        await RunAsync(Reports("behind"), NewRun + "q");

        output.Should().Contain(said);
        git.Calls.Should().Equal("fetch", "behind w1");
    }

    [Fact]
    public async Task EdgeLevelWithMaster_SaysNothing()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";

        await RunAsync(Reports("level"), NewRun + "q");

        output.Should().NotContain("behind origin/master");
    }

    [Fact]
    public async Task AGitFailure_SaysNothing_AndTheRunGoesOn()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        git.Behind = 2;
        git.FetchFails = true;

        (await RunAsync(Reports("no-git"), NewRun + "q")).Should().Be(0);

        output.Should().NotContain("behind origin/master");
        git.Calls.Should().Equal("fetch");
    }

    [Fact]
    public async Task AFailedCount_SaysNothing()
    {
        testbed.Build = testbed.Pulled = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":"w1"}}""";
        var reports = Reports("no-count");
        git.Behind = null;

        await RunAsync(reports, NewRun + "q");

        output.Should().NotContain("behind");
    }

    [Fact]
    public async Task SAtTheIntro_RecordsEachAskableCheckAsAnAreaSkip()
    {
        (await RunAsync(Reports("skip-area"), NewRun + "s\n\n\n\n")).Should().Be(0);

        var session = Report(Path.Combine(Reports("skip-area"), "phone"))["results"]!.AsArray().Where(r => (string)r!["area"]! == "session").ToList();
        string.Join(',', session.Select(r => Without(r, "knobs", "build", "answeredAt"))).Should().Be(
            """{"id":"session.a","area":"session","text":"Check A","blocking":true,"refs":["#1"],"answer":"skip","reason":"area skipped"},{"id":"session.b","area":"session","text":"Check B","blocking":false,"refs":[],"answer":"skip","reason":"area skipped"}""");
        session.Should().OnlyContain(r => r!["knobs"] != null && r["answeredAt"] != null && r["shownAt"] == null && r["log"] == null);
        testbed.Changes.Should().BeEmpty("a skipped area runs neither its setup nor its reset");
        output.Should().NotContain("Tap around: Sign in and out.").And.Contain("[Home 1/2 · run 3/4] home.a");
    }

    [Fact]
    public async Task QAtTheIntro_Stops_WithNothingToReset()
    {
        (await RunAsync(Reports("intro-q"), NewRun + "q")).Should().Be(0);

        testbed.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ARunStoppedAfterAnAreaSkip_ResumesWithoutAskingThatArea()
    {
        await RunAsync(Reports("skip-resume"), NewRun + "sq");
        await RunAsync(Reports("skip-resume"), Resume + "\n\n\n\n");

        output.Should().NotContain("== Session");
        Answers(Report(Path.Combine(Reports("skip-resume"), "phone"))).Should().Be("session.a skip,session.b skip,home.a ok,home.b ok");
    }

    [Fact]
    public async Task AKeyDuringTheCountdown_Answers()
    {
        await RunAsync(Reports("timer"), NewRun + "\nr\nt\n\nq");

        Answers(Report(Path.Combine(Reports("timer"), "phone"))).Should().Be("session.a ok,session.b ok");
        output.Should().Contain("\r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ");
    }

    [Fact]
    public async Task TDuringTheCountdown_RestartsIt_AndOtherKeysAreIgnored()
    {
        await RunAsync(Reports("timer-t"), NewRun + $"\nr\nt{Tick}xt{Tick}q");

        output.Should().Contain("3s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  2s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  2s left> \r\u001b[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ");
    }

    [Fact]
    public async Task UDuringTheCountdown_TakesBackThePreviousAnswer()
    {
        await RunAsync(Reports("timer-u"), NewRun + "\nr\ntur\n\n\nq");

        Answers(Report(Path.Combine(Reports("timer-u"), "phone"))).Should().Be("session.a ok,session.b ok");
        testbed.Changes.Should().Be("fast,expire-session mira,expire-session mira,normal,unlock", "the undone check is asked again from its first step");
    }

    [Fact]
    public async Task InputEndingDuringTheCountdown_StopsTheRun()
    {
        (await RunAsync(Reports("timer-eof"), NewRun + "\nr\nt")).Should().Be(0);

        output.Should().Contain("Stopped. Run scripts/hands-on.sh again");
    }

    [Fact]
    public async Task TheCountdown_CountsToItsEnd_ThenRingsAndPromptsAgain()
    {
        await RunAsync(Reports("countdown"), NewRun + $"\nr\nt{Tick}{Tick}{Tick}\nq");

        output.Should().Contain("  1s left> \r\u001b[K\aEnter ok  i issue  s skip  n note  t timer  u undo  q stop> \n");
        Answers(Report(Path.Combine(Reports("countdown"), "phone"))).Should().Be("session.a ok,session.b ok");
    }

    [Fact]
    public async Task ATickAtAPlainPrompt_IsNoKey()
    {
        await RunAsync(Reports("tick-plain"), NewRun + $"{Tick}\nr\n{Tick}\nq");

        Answers(Report(Path.Combine(Reports("tick-plain"), "phone"))).Should().Be("session.a ok,session.b ok");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1s")]
    [InlineData(".")]
    public async Task ATickThatIsNoPositiveNumber_IsRefused(string tick)
    {
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("tick"), new ScriptedKeys(), writer, tick).RunAsync, writer, CancellationToken.None)).Should().Be(1);

        writer.ToString().Should().Be($"hands-on: HANDS_ON_TICK is not a number of seconds above 0: {tick}\n");
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData(".5")]
    [InlineData("2")]
    public async Task ATickOfAPositiveNumber_IsTaken(string tick)
    {
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("tick-ok"), new ScriptedKeys(), writer, tick).RunAsync, writer, CancellationToken.None)).Should().Be(0);

        writer.ToString().Should().EndWith("Device? \nStopped.\n");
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
            NewRun + "\nriseen\nexpected\n" + $"{e}/with\\ space/shot\\ one.PNG {e}/b.HEIC\n{e}/missing.png {e}/noext\n{e}/noext\n\nnmine\n{e}/note.png\n\nq");

        var phone = Path.Combine(Reports("images"), "phone");
        var doc = Report(phone);
        var stem = Stem(phone);
        doc["results"]!.AsArray().Single(r => (string)r!["id"]! == "session.a")!["images"]!.ToJsonString()
            .Should().Be($"[\"{stem}/session.a-1.PNG\",\"{stem}/session.a-2.HEIC\",\"{stem}/session.a-3\"]");
        doc["results"]!.AsArray().Single(r => (string)r!["id"]! == "session.b")!["images"]!.ToJsonString().Should().Be($"[\"{stem}/session.b-1.png\"]");
        Directory.GetFiles(Path.Combine(phone, stem)).Select(Path.GetFileName).Where(f => !f!.EndsWith(".log", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            .Should().Equal("session.a-1.PNG", "session.a-2.HEIC", "session.a-3", "session.b-1.png");
        Directory.GetFiles(drop, "*", SearchOption.AllDirectories).Should().BeEmpty();
        output.Should().Contain($"nothing on that line taken: {drop}/missing.png\n");
    }

    [Fact]
    public async Task AFileGivenTwice_IsRefused_OnOneLineOrAcrossLines_AndTakenOnce()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "twice.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-twice"), NewRun + $"\nrnx\n{drop}/twice.png {drop}/twice.png\n{drop}/twice.png\n{drop}/twice.png\n\nq");

        Report(Path.Combine(Reports("images-twice"), "phone"))["results"]![0]!["images"]!.AsArray().Select(i => ((string)i!).Split('/')[1])
            .Should().Equal("session.a-1.png");
        output.Should().Contain($"or given twice; nothing on that line taken: {drop}/twice.png\n");
    }

    [Fact]
    public async Task InputEndingAtTheImagePrompt_RecordsNothing_AndMovesNoImage()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "kept.png"), "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("images-q"), NewRun + $"\nrnhalf\n{drop}/kept.png\n");

        Answers(Report(Path.Combine(Reports("images-q"), "phone"))).Should().BeEmpty();
        File.Exists(Path.Combine(drop, "kept.png")).Should().BeTrue();
    }

    [Fact]
    public async Task AFailedCommand_SaysSoAndOffersRAgain()
    {
        testbed.Failing.Add("expire-session");

        await RunAsync(Reports("command-fails"), NewRun + "\nrrs\nq");

        output.Should().Contain("expire-session failed\n  the command failed; r to try again\nr run  s skip  q stop> r");
        Answers(Report(Path.Combine(Reports("command-fails"), "phone"))).Should().Be("session.a skip");
        Read(Directory.GetFiles(Path.Combine(Reports("command-fails"), "phone"), "session.a.log", SearchOption.AllDirectories).Single())
            .Should().StartWith("$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh expire-session mira\nexpire-session failed\n$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task AnAnswer_IsRecordedWhenTheTestbedsLogsCannotBeRead()
    {
        testbed.Failing.Add("logs");

        await RunAsync(Reports("no-logs"), NewRun + "\nrnseen\n\nq");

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

        (await RunAsync(Reports("undo"), NewRun + $"\nr\nntypo\n{drop}/typo.png\n\nnx\n\nuuur\n\n\nq")).Should().Be(0);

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

    [Fact]
    public async Task U_IsOfferedAtACommandChecksFirstStepToo()
    {
        Variant(c => c["areas"]![0]!["checks"]![1]!["command"] = new JsonArray("unlock"));

        await RunAsync(Reports("undo-command"), NewRun + "\nr\nu");

        output.Should().Contain("r runs: scripts/testbed.sh unlock\nr run  s skip  u undo  q stop> u\n  took back session.a: ok");
    }

    [Fact]
    public async Task U_DoesNothingWhereThereIsNothingToTakeBack()
    {
        await RunAsync(Reports("undo-start"), NewRun + "\nuer\n\n\n\nut\nq");

        Answers(Report(Path.Combine(Reports("undo-start"), "phone"))).Should().Be("session.a ok,session.b ok,home.a ok");
        output.Should().Contain("[Session 1/2 · run 1/4] session.a  (blocking)\nCheck A\nrefs: #1\nr runs: scripts/testbed.sh expire-session mira\nr run  s skip  q stop>")
            .And.Contain("[Home 1/2 · run 3/4] home.a\nHome A\nrefs: #2 #3\nEnter ok  i issue  s skip  n note  q stop>")
            .And.NotContain("\a", "t starts no timer at a check without a wait");
    }

    [Fact]
    public async Task BlockingIssues_ComeFirstInTheReport()
    {
        Variant(c => c["areas"]![1]!["checks"]![0]!["blocking"] = true);

        await RunAsync(Reports("order"), NewRun + "\nr\niX\nY\n\n\n\niX\nY\n\n\n\n");

        Answers(Report(Path.Combine(Reports("order"), "phone"))).Should().Be("home.a issue,session.b issue,session.a ok,home.b ok");
    }

    [Fact]
    public async Task AnAnythingElseLog_HoldsNoEarlierChecksCommand()
    {
        Variant(c => c["areas"]![0]!["checks"]![1]!["command"] = new JsonArray("unlock"));

        await RunAsync(Reports("else-log"), NewRun + "\nr\nr\nnlater\n\nq");

        var phone = Path.Combine(Reports("else-log"), "phone");
        Read(Path.Combine(phone, Stem(phone), "session.anything-else-1.log")).Should().StartWith("$ scripts/testbed.sh logs ");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheResumedAreasAnswers_AndAsksAgain()
    {
        await RunAsync(Reports("undo-resume"), NewRun + "\nr\nq");
        await RunAsync(Reports("undo-resume"), Resume + "\nuq");

        Answers(Report(Path.Combine(Reports("undo-resume"), "phone"))).Should().BeEmpty();
        output.Should().Contain("[Session 2/2 · run 2/4] session.b\nCheck B\nEnter ok  i issue  s skip  n note  t timer  u undo  q stop> u\n  took back session.a: ok\n")
            .And.Contain("[Session 1/2 · run 1/4] session.a");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLastAnswered_NotTheReportsFirst()
    {
        await RunAsync(Reports("undo-order"), NewRun + "\nr\niX\nY\n\nq");
        await RunAsync(Reports("undo-order"), Resume + "u");

        output.Should().Contain("took back session.b: issue\n  $ scripts/testbed.sh fast\n\n[Session 2/2 · run 2/4] session.b", "an undo back into a check runs the setup first");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLaterCheck_OfAnswersGivenInOneSecond()
    {
        timeline.Clock.AutoAdvanceAmount = TimeSpan.Zero;
        await RunAsync(Reports("undo-tie"), NewRun + "\nr\n\nq");
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        await RunAsync(Reports("undo-tie"), Resume + "u");

        output.Should().Contain("took back session.b: ok");
    }

    [Fact]
    public async Task U_AfterAResume_LeavesAnEarlierSessionsImageBesideTheReport()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        await File.WriteAllTextAsync(Path.Combine(drop, "shot.png"), "", TestContext.Current.CancellationToken);
        await RunAsync(Reports("undo-image"), NewRun + $"\nrnx\n{drop}/shot.png\n\nq");

        await RunAsync(Reports("undo-image"), Resume + "\nuq");

        var phone = Path.Combine(Reports("undo-image"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        File.Exists(Path.Combine(phone, Stem(phone), "session.a.log")).Should().BeFalse("its log is deleted");
        output.Should().Contain($"  {kept} stays beside the report\n  took back session.a: note");
    }

    [Fact]
    public async Task AResumedArea_DoesNotOfferToTakeBackItsAreaSkip()
    {
        await RunAsync(Reports("skip-new"), NewRun + "sq");
        Variant(c => c["areas"]![0]!["checks"]!.AsArray().Add(JsonNode.Parse(/*lang=json,strict*/ """{ "id": "session.new", "text": "New", "devices": ["phone"], "blocking": false, "refs": [] }""")));

        await RunAsync(Reports("skip-new"), Resume + "\nq");

        output.Should().Contain("[Session 3/3 · run 3/5] session.new\nNew\nEnter ok  i issue  s skip  n note  q stop> q");
    }

    [Fact]
    public async Task ACheckAddedBeforeAnsweredOnes_IsAsked_AndTheAnsweredOnesAreNot()
    {
        await RunAsync(Reports("added"), NewRun + "\nr\nq");
        Variant(c => c["areas"]![0]!["checks"]!.AsArray().Insert(0, JsonNode.Parse(/*lang=json,strict*/ """{ "id": "session.new", "text": "New", "devices": ["phone"], "blocking": false, "refs": [] }""")));

        await RunAsync(Reports("added"), Resume + "\n\nq");

        output.Should().Contain("[Session 1/3 · run 1/5] session.new").And.Contain("[Session 3/3 · run 3/5] session.b")
            .And.NotContain("] session.a");
    }

    [Fact]
    public async Task AnAreaWhoseAnythingElseEnded_IsNotAskedAgainOnResume()
    {
        await RunAsync(Reports("ended"), NewRun + "\nr\n\n\nq");
        await RunAsync(Reports("ended"), Resume + "\n\n\n\n");

        output.Should().NotContain("== Session").And.Contain("[Home 1/2 · run 3/4] home.a");
        var doc = Report(Path.Combine(Reports("ended"), "phone"));
        doc["areasDone"]!.ToJsonString().Should().Be("""["session","home"]""");
        Answers(doc).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok");
    }

    [Fact]
    public async Task APartlyAnsweredAreaSkippedOnResume_KeepsItsAnswers_AndIsNotAskedAgain()
    {
        await RunAsync(Reports("partly"), NewRun + "\nr\nq");
        await RunAsync(Reports("partly"), Resume + "sq");
        await RunAsync(Reports("partly"), Resume + "q");

        output.Should().NotContain("== Session").And.Contain("== Home (area 2 of 2) ==");
        var doc = Report(Path.Combine(Reports("partly"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.b skip");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task ARunStoppedAtALaterAreasAnythingElse_AsksItAgainOnResume()
    {
        await RunAsync(Reports("else-home"), NewRun + "\nr\n\n\n\n\n\nq");
        await RunAsync(Reports("else-home"), Resume);

        output.Should().NotContain("== Session").And.Contain("== Home ==\nTap around: Scroll.\nAnything else?");
    }

    [Fact]
    public async Task U_AfterAResume_TakesBackTheLatestAnswer_EvenOfAnEarlierCheck()
    {
        await RunAsync(Reports("undo-latest"), NewRun + "\nr\nq");
        Variant(c => c["areas"]![0]!["checks"]!.AsArray().Insert(0, JsonNode.Parse(/*lang=json,strict*/ """{ "id": "session.new", "text": "New", "devices": ["phone"], "blocking": false, "refs": [] }""")));
        await RunAsync(Reports("undo-latest"), Resume + "\n\nq");

        await RunAsync(Reports("undo-latest"), Resume + "\nuq");

        output.Should().Contain("took back session.new: ok\n\n[Session 1/3 · run 1/5] session.new");
    }

    [Fact]
    public async Task U_AtAResumedAnythingElse_TakesBackANoteFromBeforeTheResume()
    {
        await RunAsync(Reports("else-old-note"), NewRun + "\nr\n\nnearly\n\nq");

        await RunAsync(Reports("else-old-note"), Resume + "u\nq");

        Answers(Report(Path.Combine(Reports("else-old-note"), "phone"))).Should().Be("session.a ok,session.b ok");
        output.Should().Contain("took back session.anything-else: note\nAnything else? i issue  n note  u undo  Enter done  q stop> \n\n== Home (area 2 of 2) ==");
    }

    [Fact]
    public async Task AnAreaWhoseChecksAreGone_StillEndsItsAnythingElse_AndUndoesToNothing()
    {
        await RunAsync(Reports("gone"), NewRun + "\nr\n\nq");
        Variant(c => c["areas"]![0]!["checks"] = new JsonArray());

        await RunAsync(Reports("gone"), Resume + "uuse\nq");

        output.Should().Contain("took back session.a: ok\nAnything else? i issue  n note  Enter done  q stop> \n\n== Home (area 1 of 1) ==");
        Answers(Report(Path.Combine(Reports("gone"), "phone"))).Should().BeEmpty();
    }

    [Fact]
    public async Task ADoneAreaThatGainsACheck_IsAskedAgain_AndIsListedDoneOnce()
    {
        await RunAsync(Reports("done-twice"), NewRun + "\nr\n\n\nq");
        Variant(c => c["areas"]![0]!["checks"]!.AsArray().Add(JsonNode.Parse(/*lang=json,strict*/ """{ "id": "session.new", "text": "New", "devices": ["phone"], "blocking": false, "refs": [] }""")));

        await RunAsync(Reports("done-twice"), Resume + "\n\n\nq");

        var doc = Report(Path.Combine(Reports("done-twice"), "phone"));
        Answers(doc).Should().Be("session.a ok,session.b ok,session.new ok");
        doc["areasDone"]!.ToJsonString().Should().Be("""["session"]""");
    }

    [Fact]
    public async Task AReportWithoutAreasDone_IsResumed_AndGainsThem()
    {
        var phone = Path.Combine(Reports("old"), "phone");
        await WriteReportAsync("old", "20260101T000000Z", /*lang=json,strict*/ """
            {"device":"phone","scope":"blocking","build":{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":null}},"finished":null,"results":[]}
            """);

        (await RunAsync(Reports("old"), Resume + "\nr\n\n\n\n\n")).Should().Be(0);

        Report(phone)["areasDone"]!.ToJsonString().Should().Be("""["session","home"]""");
    }

    [Fact]
    public async Task AnImageWhosePlaceIsTakenAgain_StaysBesideTheReport_AndSaysWhere()
    {
        var drop = Path.Combine(root, "drop");
        Directory.CreateDirectory(drop);
        var taken = Path.Combine(drop, "taken.png");
        await File.WriteAllTextAsync(taken, "", TestContext.Current.CancellationToken);

        await RunAsync(Reports("undo-taken"), NewRun + $"\nrnx\n{taken}\n\n", () => File.WriteAllText(taken, ""), "uq");

        var phone = Path.Combine(Reports("undo-taken"), "phone");
        var kept = Path.Combine(phone, Stem(phone), "session.a-1.png");
        File.Exists(kept).Should().BeTrue();
        output.Should().Contain($"{taken} stays at {kept}\n");
    }

    [Fact]
    public async Task Q_StopsTheRun_RunningTheReset_AndAResumeContinuesTheReport()
    {
        var reports = Reports("resume");
        (await RunAsync(reports, NewRun + "\nr\nq")).Should().Be(0);
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        var phone = Path.Combine(reports, "phone");
        var stopped = Report(phone);
        stopped["finished"].Should().BeNull();
        stopped["results"]!.AsArray().Should().HaveCount(1);
        output.Should().EndWith($"\nStopped. Run scripts/hands-on.sh again to resume {Directory.GetFiles(phone).Single()}.\n  $ scripts/testbed.sh normal\n  $ scripts/testbed.sh unlock\n");

        (await RunAsync(reports, Resume + "\nsno time\n\n\n\n\n\n")).Should().Be(0);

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
        await RunAsync(Reports("two-blocking"), NewRun + "\nriseen A\nexpected A\n\n\n\n\n\niseen B\nexpected B\n\n\n");

        output.Should().Contain("\nAnswers: 2 ok, 2 issue, 0 note, 0 skip\nBlocking issues: session.a, home.b\n");
    }

    [Fact]
    public async Task AResumeOnAnotherBuild_SaysSo()
    {
        var reports = Reports("resume-build");
        await RunAsync(reports, NewRun + "q");
        testbed.Build = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"later"},"worker":{"image":"worker:edge","revision":null}}""";

        await RunAsync(reports, Resume + "q");

        output.Should().Contain("The testbed runs another build than the report records: {\"api\":{\"image\":\"api:edge\",\"revision\":\"later\"},\"worker\":{\"image\":\"worker:edge\",\"revision\":null}}\n");
    }

    [Fact]
    public async Task ARunStoppedAtAnythingElse_AsksItAgainOnResume_WithoutTheSetup()
    {
        await RunAsync(Reports("else"), NewRun + "\nr\n\nq");
        await RunAsync(Reports("else"), Resume + "enlater\n\n\n\n\n\n\n");

        Answers(Report(Path.Combine(Reports("else"), "phone"))).Should().Be("session.a ok,session.b ok,session.anything-else note,home.a ok,home.b ok");
        testbed.Changes.Should().BeEmpty();
        output.Should().Contain("== Session ==\nTap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop> n\n", "other keys do nothing");
    }

    [Fact]
    public async Task EachAnythingElseNote_IsNumbered()
    {
        await RunAsync(Reports("else-twice"), NewRun + "\nr\n\nnfirst\n\nnsecond\n\nq");

        var phone = Path.Combine(Reports("else-twice"), "phone");
        Directory.GetFiles(Path.Combine(phone, Stem(phone))).Select(Path.GetFileName).Order(StringComparer.Ordinal)
            .Should().Equal("session.a.log", "session.anything-else-1.log", "session.anything-else-2.log");
    }

    [Fact]
    public async Task UAtAResumedAnythingElse_TakesBackItsNote()
    {
        await RunAsync(Reports("else-undo"), NewRun + "\nr\n\nq");
        await RunAsync(Reports("else-undo"), Resume + "nlater\n\nu\n\n\n\n\n");

        Answers(Report(Path.Combine(Reports("else-undo"), "phone"))).Should().Be("session.a ok,session.b ok,home.a ok,home.b ok");
    }

    [Fact]
    public async Task InputEndingMidRun_StopsIt_AndRunsTheReset()
    {
        (await RunAsync(Reports("eof"), NewRun + "\nr\n")).Should().Be(0);

        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFailedReset_TurnsTheExitNonZero_AndTheRestStillRuns()
    {
        testbed.Failing.Add("normal");

        (await RunAsync(Reports("failing"), NewRun + "\nr\n\n\n\n\n\n\n")).Should().Be(1);

        output.Should().Contain("normal failed").And.Contain("hands-on: the reset [\"normal\"] failed");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFileFailure_EndsTheRunWithItsMessage_AndStillRunsTheReset()
    {
        var reports = Reports("vanishing");

        (await RunAsync(reports, NewRun + "\nr\n", () => Directory.Delete(reports, recursive: true), "\n")).Should().Be(1);

        output.Should().MatchRegex(@"\nhands-on: Could not find a part of the path '[^']+'\.\n");
        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
    }

    [Fact]
    public async Task AFailedSetup_IsSaid_AndRTriesItAgain()
    {
        testbed.Failing.Add("fast");

        (await RunAsync(Reports("setup-retry"), NewRun + "\n", (Action)(() => testbed.Failing.Remove("fast")), "rq")).Should().Be(0);

        output.Should().Contain("fast failed\n  the setup [\"fast\"] failed\nr try again  s skip area  q stop> r\n  $ scripts/testbed.sh fast\n\n[Session 1/2 · run 1/4] session.a");
        testbed.Changes.Should().Be("fast,fast,normal,unlock");
    }

    [Fact]
    public async Task SAfterAFailedSetup_ResetsFirst_ThenSkipsTheArea()
    {
        Variant(c => c["areas"]![0]!["setup"] = JsonNode.Parse("""[["fast"], ["due", "mira"]]"""));
        testbed.Failing.Add("due");

        (await RunAsync(Reports("setup-skip"), NewRun + "\ns\n\n\n\n")).Should().Be(0);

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

        (await RunAsync(Reports("setup-fails"), NewRun + "\nq")).Should().Be(0);

        output.Should().Contain("r try again  s skip area  q stop> q\n\nStopped. Run scripts/hands-on.sh again to resume ");
        testbed.Changes.Should().Be("fast,normal,unlock");
    }

    [Fact]
    public async Task R_RunsACommandAgainAtTheAnswer_AndSaysWhenItFails()
    {
        (await RunAsync(Reports("again"), NewRun + "\nrr", (Action)(() => testbed.Failing.Add("expire-session")), "r\nq")).Should().Be(0);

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
        await using var writer = new StringWriter();

        var status = await Dispatched.RunAsync("hands-on", Wizard(Reports("interrupt"), new ScriptedKeys(NewRun + "\n\n"), writer).RunAsync, writer, stop.Token);

        status.Should().Be(Dispatched.SignalCode);
        testbed.Changes.Should().Be("fast,normal,unlock");
        var phone = Path.Combine(Reports("interrupt"), "phone");
        writer.ToString().Should().Contain($"\nRun scripts/hands-on.sh again to resume {Directory.GetFiles(phone).Single()}.\n  $ scripts/testbed.sh normal\n");
    }

    [Fact]
    public async Task ASignalBeforeAReport_GivesNoResumeHint()
    {
        using var stop = new CancellationTokenSource();
        await using var writer = new StringWriter();

        var status = await Dispatched.RunAsync("hands-on", Wizard(Reports("early"), new ScriptedKeys((Action)stop.Cancel, "1\n"), writer).RunAsync, writer, stop.Token);

        status.Should().Be(Dispatched.SignalCode);
        writer.ToString().Should().NotContain("resume");
    }

    [Theory]
    [InlineData("0\n9\nx\n1\ns2\n\niOS\nSafari\nq", "phone")]
    [InlineData("2\ns0\n4\n2\n\nmac\nFF\nq", "laptop")]
    public async Task AWrongDeviceOrScope_IsAskedAgain(string keys, string device)
    {
        await RunAsync(Reports("ask-again"), keys);

        Report(Path.Combine(Reports("ask-again"), device))["deviceName"]!.ToString().Should().Be(device == "phone" ? "Phone" : "Laptop");
        output.Should().StartWith("  1 Phone\n  2 Laptop\nDevice? ");
    }

    [Fact]
    public async Task AnUnreadableStatus_StopsTheRun()
    {
        var status = await RunWithStatusAsync(failAt: 1);

        status.Should().Be(1);
        output.Should().Contain("hands-on: cannot read the testbed's status: run scripts/testbed.sh first");
    }

    [Fact]
    public async Task AnUnreadableStatusAtAnAnswer_RecordsItWithoutKnobsAndBuild_AndTheRunGoesOn()
    {
        var status = await RunWithStatusAsync(failAt: 3, NewRun + "\nr\n\nq");

        status.Should().Be(0);
        output.Should().Contain("q stop> \n  the testbed's status could not be read; recorded without its knobs and build\n");
        var results = Report(Path.Combine(Reports("status"), "phone"))["results"]!.AsArray();
        results[0]!.ToJsonString().Should().StartWith("""{"id":"session.a",""").And.Contain(""","knobs":null,"build":null,"answeredAt":""");
        results[1]!["build"].Should().NotBeNull();
        output.Split("could not be read").Should().HaveCount(2, "a readable status is not mentioned");
    }

    [Fact]
    public async Task AnUnreadableStatusAtAnAreaSkip_RecordsTheSkips()
    {
        var status = await RunWithStatusAsync(failAt: 3, NewRun + "sq");

        status.Should().Be(0);
        Report(Path.Combine(Reports("status"), "phone"))["results"]!.AsArray().Should().HaveCount(2)
            .And.OnlyContain(r => r.ToJsonString().Contains(""","knobs":null,"build":null,""", StringComparison.Ordinal));
    }

    private async Task<int> RunWithStatusAsync(int failAt, string keys = NewRun)
    {
        await using var writer = new StringWriter();
        var failing = new StatusFailingTestbed(testbed, failAt);
        var clock = timeline.Clock;
        var wizard = new Wizard(
            new HandsOnSettings(checks, Reports("status"), null),
            new WizardSeams(new ScriptedKeys(keys), writer, writer, failing, git, clock));
        var status = await Dispatched.RunAsync("hands-on", wizard.RunAsync, writer, CancellationToken.None);
        output = writer.ToString();
        return status;
    }

    [Fact]
    public async Task Check_PassesAValidFile()
    {
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("check"), new ScriptedKeys(), writer).CheckAsync, writer, CancellationToken.None)).Should().Be(0);

        writer.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task Check_PrintsEachError()
    {
        Variant(c =>
        {
            c["areas"]![1]!["id"] = "session";
            c["areas"]![0]!["checks"]![1]!.AsObject().Remove("blocking");
        });
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("check"), new ScriptedKeys(), writer).CheckAsync, writer, CancellationToken.None)).Should().Be(1);

        writer.ToString().Should().Be("hands-on: check session.b: blocking is missing or not a boolean\nhands-on: duplicate area id session\n");
    }

    [Theory]
    [InlineData("{")]
    [InlineData(null)]
    public async Task Check_RefusesAFileThatIsNotJson(string? text)
    {
        if (text is null)
            File.Delete(checks);
        else
            await File.WriteAllTextAsync(checks, text, TestContext.Current.CancellationToken);
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("check"), new ScriptedKeys(), writer).CheckAsync, writer, CancellationToken.None)).Should().Be(1);

        writer.ToString().Should().Be($"hands-on: {checks} is not valid JSON\n");
    }

    [Fact]
    public async Task Check_WithoutTheCommandsListing_Fails()
    {
        testbed.Failing.Add("arities");
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("check"), new ScriptedKeys(), writer).CheckAsync, writer, CancellationToken.None)).Should().Be(1);

        writer.ToString().Should().Be("hands-on: cannot read the commands' arguments from /repo/scripts/testbed.sh\n");
    }

    [Fact]
    public async Task CheckWithoutTheCases_Fails()
    {
        testbed.Failing.Add("cases");
        await using var writer = new StringWriter();

        (await Dispatched.RunAsync("hands-on", Wizard(Reports("check"), new ScriptedKeys(), writer).CheckAsync, writer, CancellationToken.None)).Should().Be(1);

        writer.ToString().Should().Be("hands-on: cannot read the cases' ids from /repo/scripts/testbed.sh\n");
    }

    [Fact]
    public async Task ARunWithAnInvalidFile_AsksNothing()
    {
        Variant(c => c["areas"]![1]!["id"] = "session");

        (await RunAsync(Reports("invalid"), NewRun)).Should().Be(1);

        output.Should().Be("hands-on: duplicate area id session\n");
    }

    private sealed class StatusFailingTestbed(FakeTestbed inner, int failAt) : ITestbed
    {
        private int reads;

        public string Path => inner.Path;

        public Task<JsonObject?> CommandsAsync(CancellationToken ct) => inner.CommandsAsync(ct);

        public Task<JsonArray?> CasesAsync(CancellationToken ct) => inner.CasesAsync(ct);

        public Task<JsonObject?> StatusAsync(CancellationToken ct)
            => ++reads == failAt ? Task.FromResult<JsonObject?>(null) : inner.StatusAsync(ct);

        public Task<JsonObject?> PullAsync(CancellationToken ct) => inner.PullAsync(ct);

        public Task<bool> RunAsync(IReadOnlyList<string> command, TextWriter output, CancellationToken ct) => inner.RunAsync(command, output, ct);

        public Task<(bool Read, string Logs)> LogsAsync(string since, string until, CancellationToken ct) => inner.LogsAsync(since, until, ct);
    }
}
