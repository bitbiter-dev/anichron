using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Terminal;
using System.Text.Json.Nodes;
using static Anichron.Tools.Tests.Unit.HandsOn.StartKeys;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary><c>verify</c>: a run that asks only an earlier report's findings again.</summary>
public sealed class VerifyTests : IAsyncDisposable
{
    private const string Run = "20260101T000000Z";
    private const string At = "2026-01-01T00:01:00Z";
    private const string Details = "iOS\nSafari\n";

    private readonly ScratchDirectory work = new(Path.GetTempPath(), "hands-on-verify-");
    private readonly string root;
    private readonly string phone;
    private readonly string checks;
    private readonly FakeTestbed testbed = new() { Build = Build("abc", "def") };
    private readonly Timeline timeline = new();
    private readonly FakeHandsOnGit git = new();
    private readonly FakeHandsOnGitHub gitHub = new();
    private string output = "";

    public VerifyTests()
    {
        root = Path.GetFullPath(work.Path);
        phone = Path.Combine(root, "reports", "phone");
        Directory.CreateDirectory(phone);
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero));
        timeline.Clock.AutoAdvanceAmount = TimeSpan.FromSeconds(1);
        var files = HandsOnFixture.Files();
        files.StepsOf("home").Add(HandsOnFixture.Step("home.dark", needs: "dark"));
        checks = files.WriteTo(root);
        git.Commits["abc"] = ["fix"];
        git.Commits["def"] = ["fix"];
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        work.Dispose();
    }

    private static string Build(string api, string worker) => $$"""{"api":{"revision":"{{api}}"},"worker":{"revision":"{{worker}}"} }""";

    private static string Finding(string id, string line, string more = "", string area = "")
        => $$"""{"id":"{{id}}","area":"{{(area.Length > 0 ? area : id.Split('.')[0])}}","do":"Did {{id}}.","see":"Saw {{id}}.","blocking":false,"refs":[],"answer":"finding","finding":"{{line}}","answeredAt":"{{At}}"{{more}}}""";

    private string Write(string name, string results, string more = "")
    {
        var path = Path.Combine(phone, $"{name}.json");
        File.WriteAllText(path, $$"""{"device":"phone","scope":"all","build":{{Build("old1234567", "old7654321")}},"finished":null,"results":[{{results}}]{{more}}}""");
        return path;
    }

    private async Task<int> RunAsync(string? report, bool all, params object[] keys)
    {
        testbed.Calls.Clear();
        await using var writer = new StringWriter();
        var settings = new HandsOnSettings(checks, Path.Combine(root, "reports"), root, null);
        var seams = new WizardSeams(
            new ScriptedKeys(keys), writer, new PrefixedWriter(writer, "hands-on: "), testbed, git, gitHub, timeline.Clock, Display.Log);
        var request = new VerifyRequest(report, all);
        var status = await Dispatched.RunAsync("hands-on", ct => Wizard.RunAsync(settings, seams, request, ct), writer, TestContext.Current.CancellationToken);
        output = writer.ToString();
        return status;
    }

    private JsonNode Written() => JsonNode.Parse(File.ReadAllText(Directory.GetFiles(phone, "202603*.json").Single()))!;

    private static string Answers(JsonNode report) => string.Join(',', report["results"]!.AsArray().Select(result => $"{result!["id"]} {result["answer"]}"));

    private static JsonNode ResultOf(JsonNode report, string id) => report["results"]!.AsArray().Single(result => (string)result!["id"]! == id)!;

    [Fact]
    public async Task TheDevicesLatestRun_HasItsFindingsAskedAgain_InTheirAreasState_WithoutAnythingElse()
    {
        gitHub.Issues[1] = new FindingIssue(1, "A flickers", FindingIssueState.Closed, ["fix"]);
        Write("20251201T000000Z", Finding("home.a", "older"));
        Write(Run, $"{Finding("home.b", "cards jump")},{Finding("session.a", "it flickers", ",\"issue\":1")}");
        Write("20260102T000000Z", "", ",\"verifies\":\"other.json\"");

        (await RunAsync(null, false, $"{Phone}\n{NoBaseline}\n{Details}\nr\n\nfstill jumps\n\n")).Should().Be(0);

        testbed.Changes.Should().Be("fast,expire-session mira,normal,unlock");
        var report = Written();
        Answers(report).Should().Be("home.b finding,session.a ok");
        ((string)report["verifies"]!).Should().Be($"{Run}.json");
        report["scope"].Should().BeNull();
        report["finished"].Should().NotBeNull();
        var there = ResultOf(report, "home.b");
        ((string)there["finding"]!).Should().Be("still jumps");
        ((string)there["verifies"]!).Should().Be(At);
        ((string)there["see"]!).Should().Be("Home B.", "the check is recorded as it is now");
        ((bool)there["blocking"]!).Should().BeTrue();
        there["issue"].Should().BeNull();
        ((int)ResultOf(report, "session.a")["issue"]!).Should().Be(1);
        ((string)ResultOf(report, "session.a")["build"]!["api"]!["revision"]!).Should().Be("abc");
        output.Should().Contain("  2 Laptop\nDevice? ").And.NotContain("Anything else?").And.NotContain("Scope?")
            .And.Contain($"Asked again: 2 of 2 findings of {Path.Combine(phone, Run)}.json\nEnter start  q stop> \n")
            .And.Contain("\n\nFound  it flickers\nOn     api old1234, worker old7654\nIssue  #1, closed: A flickers\n")
            .And.Contain("\nFound  cards jump\nOn     api old1234, worker old7654\nIssue  none recorded\n")
            .And.Contain("Enter fixed  f still there  s skip  r run again  a areas  d details  q stop> \n")
            .And.Contain("1 fixed, 0 still there, 0 skip")
            .And.Contain("Answers: 1 fixed, 1 still there, 0 skip\n");
    }

    [Fact]
    public async Task FindingsNotAsked_AreListedWithTheReason_AndDroppedOnesCounted()
    {
        gitHub.Issues[4] = new FindingIssue(4, "Home", FindingIssueState.Open, []);
        var path = Write(
            Run, $"{Finding("home.a", "late", ",\"issue\":4")},{Finding("home.b", "meant so", ",\"dropped\":\"as designed\"")},{Finding("session.a", "torn")}");

        await RunAsync(path, false, $"{NoBaseline}q");

        output.Should().Contain($"Asked again: 1 of 3 findings of {path}\n  not home.a, #4 is open: late\n  not 1 dropped\n").And.EndWith("\nStopped.\n");
        Directory.GetFiles(phone).Should().ContainSingle("nothing was answered");
    }

    [Fact]
    public async Task WhenNoFindingIsAsked_ItEnds()
    {
        gitHub.Issues[4] = new FindingIssue(4, "Home", FindingIssueState.Open, []);
        var path = Write(Run, Finding("home.a", "late", ",\"issue\":4"));

        (await RunAsync(path, false, NoBaseline)).Should().Be(0);

        output.Should().EndWith("  not home.a, #4 is open: late\n");
    }

    [Fact]
    public async Task AReportWithoutFindings_IsSaidBeforeTheTestbedIsAsked()
    {
        var path = Write(Run, "");

        (await RunAsync(path, false)).Should().Be(0);

        output.Should().Be($"{path} has no findings.\n");
        testbed.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task All_AsksWhateverTheIssue_AndShowsAnUnknownState_WithoutGitHub()
    {
        gitHub.Issues[4] = new FindingIssue(4, "Home", FindingIssueState.Open, []);
        gitHub.Issues[5] = new FindingIssue(5, "B", FindingIssueState.NotPlanned, []);
        var path = Write(
            Run, $"{Finding("home.a", "late", ",\"issue\":4")},{Finding("home.b", "torn", ",\"issue\":5")},{Finding("session.a", "gone", ",\"issue\":6")}");

        await RunAsync(path, true, $"{NoBaseline}\n{Details}\nr\n\n\nq");

        output.Should().Contain("Issue  #6, state unknown\n").And.Contain("Issue  #4, open: Home\n").And.Contain("Issue  #5, closed as not planned: B\n")
            .And.Contain($"Run scripts/hands-on.sh verify {path} --all again to resume ");
    }

    [Fact]
    public async Task WithoutGitHub_ItStops_AndNamesAll()
    {
        var path = Write(Run, Finding("home.a", "late", ",\"issue\":4"));

        (await RunAsync(path, false, NoBaseline)).Should().Be(1);

        output.Should().EndWith("hands-on: gh issue view failed: no such host\nhands-on: verify --all asks every finding without its issue's state\n");
    }

    [Fact]
    public async Task AFindingWhoseCheckIsGone_IsAskedAsRecorded_InItsAreaOrWithoutOne()
    {
        var old = $$"""{"id":"lost.x","area":"lost","text":"Do it all.","blocking":true,"refs":["#7"],"answer":"finding","finding":"no","needs":"gone","answeredAt":"{{At}}"}""";
        var path = Write(Run, $"{old},{Finding("session.old", "torn")},{Finding("session.anything-else", "one")},{Finding("session.anything-else", "two").Replace("00:01:00", "00:02:00")},{Finding("session.b", "slow")}");

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\n\n\nfstill\n\n\n\n");

        testbed.Changes.Should().Be("fast,normal,unlock", "the lost area has no setup");
        var report = Written();
        Answers(report).Should().Be("session.anything-else finding,session.b ok,session.old ok,session.anything-else ok,lost.x ok");
        output.Should().Contain("\nSession 1/4 · run 1/5\n").And.Contain("Session 4/4 · run 4/5\n").And.Contain("\nlost 1/1 · run 5/5\n")
            .And.Contain("\nThe checks no longer have this area.\nStart in: Where the finding was\n")
            .And.Contain("Do   Do it all.\n\nSee  ▸ What was found no longer shows.  blocking\n");
        ((string)ResultOf(report, "session.old")["do"]!).Should().Be("Did session.old.");
        ((string)ResultOf(report, "session.old")["see"]!).Should().Be("Saw session.old.");
        ResultOf(report, "lost.x")["refs"]!.ToJsonString().Should().Be("""["#7"]""");
        ResultOf(report, "lost.x")["needs"].Should().BeNull("its condition is gone");
        var again = report["results"]![0]!;
        ((string)again["verifies"]!).Should().Be("2026-01-01T00:02:00Z");
        ((string)again["log"]!).Should().EndWith("/session.anything-else-1.log");
    }

    [Fact]
    public async Task ARecordedFindingWithoutRefs_IsAskedWithNone()
    {
        var path = Write(Run, Finding("home.old", "torn").Replace("\"refs\":[],", "", StringComparison.Ordinal));

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\n");

        ResultOf(Written(), "home.old")["refs"]!.ToJsonString().Should().Be("[]");
    }

    [Fact]
    public async Task AFindingUnderACondition_IsAskedInItsPass()
    {
        var path = Write(Run, $"{Finding("home.dark", "pale")},{Finding("home.old", "dim", ",\"needs\":\"dark\"")}");

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\n\n\n");

        Answers(Written()).Should().Be("home.dark ok,home.old ok");
        output.Should().Contain("\nDark appearance\n").And.Contain("Set the device to dark.").And.Contain("Set the device to light.")
            .And.NotContain("\nHome (area");
        ((string)ResultOf(Written(), "home.old")["needs"]!).Should().Be("dark");
    }

    [Fact]
    public async Task AFindingsImages_AreShownWithTheirPaths_AndItsOwnBuild()
    {
        var path = Write(Run, Finding("home.a", "late", $",\"images\":[\"{Run}/home.a-1.png\"],\"build\":{Build("fff", "eee")}"));

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\nq");

        output.Should().Contain($"Found  late\nOn     api fff, worker eee\nImage  {Path.Combine(phone, Run, "home.a-1.png")}\nIssue  none recorded\n");
    }

    [Fact]
    public async Task ASkipWithAnIssue_ShowsItsReason_AndAnUnsaidOneItsAnswer()
    {
        gitHub.Issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix"]);
        static string Skip(string id, string more) => $$"""{"id":"{{id}}","area":"home","answer":"skip","issue":1,"answeredAt":"{{At}}"{{more}}}""";
        var path = Write(Run, $"{Skip("home.a", ",\"reason\":\"no menu\"")},{Skip("home.b", "")}");

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\nq");

        output.Should().Contain("Found  no menu\n").And.Contain("Found  answered skip\n");
    }

    [Fact]
    public async Task AnUnfinishedVerification_IsContinued_WithWhatItAnswered()
    {
        gitHub.Issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix"]);
        var path = Write(Run, $"{Finding("home.a", "late")},{Finding("home.b", "torn", ",\"issue\":1")}");
        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\nq");
        output.Should().EndWith($"\nStopped. Run scripts/hands-on.sh verify {path} again to resume {Directory.GetFiles(phone, "202603*.json").Single()}.\n");

        (await RunAsync(path, false, "\n\nbq")).Should().Be(0);
        output.Should().Contain($"Resuming {Directory.GetFiles(phone, "202603*.json").Single()}.\nAsked again: 2 of 2 findings")
            .And.Contain("Answered: fixed\n").And.Contain("Enter fixed  f still there  s skip  c continue the run").And.NotContain("OS and version?");
        (await RunAsync(path, false, "\n\n\n")).Should().Be(0);

        var report = Written();
        Answers(report).Should().Be("home.a ok,home.b ok");
        report["finished"].Should().NotBeNull();
        (await RunAsync(path, false, NoBaseline)).Should().Be(0);
        output.Should().Contain("  not home.a, fixed: late\n  not home.b, fixed: torn\n");
    }

    [Fact]
    public async Task AContinuedVerification_LeavesOutAFindingARunAnsweredSince()
    {
        var path = Write(Run, $"{Finding("session.a", "late")},{Finding("home.b", "torn")}");
        await RunAsync(path, false, $"{NoBaseline}\n{Details}\nsno time\nq");
        Write("20260401T000000Z", Finding("session.a", "worse").Replace("2026-01-01", "2026-04-01", StringComparison.Ordinal));

        (await RunAsync(path, false, "\n\n\n")).Should().Be(0);

        output.Should().NotContain("Anything else?").And.Contain("Asked again: 1 of 2 findings").And.Contain("  not session.a, asked again since: late\n").And.Contain("\nHome 1/1 · run 1/1\n");
    }

    [Fact]
    public async Task AContinuedVerification_KeepsWhatItAnswered_ThoughItsIssueOpenedAgain()
    {
        gitHub.Issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix"]);
        var path = Write(Run, $"{Finding("home.a", "late", ",\"issue\":1")},{Finding("home.b", "torn")}");
        await RunAsync(path, false, $"{NoBaseline}\n{Details}\n\nq");
        gitHub.Issues[1] = new FindingIssue(1, "t", FindingIssueState.Open, []);

        await RunAsync(path, false, "\n\nq");

        output.Should().Contain("Asked again: 2 of 2 findings").And.Contain("\nHome 2/2 · run 2/2\n");
    }

    [Fact]
    public async Task AnotherReportsUnfinishedVerification_IsLeftAlone()
    {
        Write("20260102T000000Z", "", ",\"verifies\":\"other.json\"");
        var path = Write(Run, Finding("home.a", "late"));

        await RunAsync(path, false, $"{NoBaseline}\n{Details}q");

        output.Should().NotContain("Resuming");
        ((string)Written()["verifies"]!).Should().Be($"{Run}.json");
    }

    [Fact]
    public async Task ASkippedArea_LeavesItsFindingsSkipped_ToBeAskedNextTime()
    {
        var path = Write(Run, Finding("home.a", "late"));

        await RunAsync(path, false, $"{NoBaseline}\n{Details}s");

        ((string)ResultOf(Written(), "home.a")["reason"]!).Should().Be("area skipped");
        await RunAsync(path, false, $"{NoBaseline}q");
        output.Should().Contain("Asked again: 1 of 1 findings");
    }

    [Fact]
    public async Task AnIssueCorrectedAfterASkippedVerification_IsTheFindings()
    {
        gitHub.Issues[4] = new FindingIssue(4, "Wrong", FindingIssueState.Closed, ["fix"]);
        gitHub.Issues[5] = new FindingIssue(5, "Right", FindingIssueState.Closed, ["fix"]);
        var path = Write(Run, Finding("home.a", "late", ",\"issue\":4"));
        await RunAsync(path, false, $"{NoBaseline}\n{Details}\nsno time\n");
        ResultOf(Written(), "home.a")["issue"].Should().BeNull("nothing was recorded on the skip");
        RunReport.Load(path).Record("home.a", At, 5, null);

        await RunAsync(path, false, $"{NoBaseline}\n{Details}\nq");

        output.Should().Contain("Issue  #5, closed: Right\n");
    }

    [Fact]
    public async Task AReportThatCannotBeVerified_StopsIt()
    {
        var verifying = Write("20260102T000000Z", "", ",\"verifies\":\"other.json\"");
        (await RunAsync(verifying, false)).Should().Be(1);
        output.Should().Be($"hands-on: {verifying} asks the findings of other.json again: name that one\n");

        var foreign = Write("20260103T000000Z", "");
        await File.WriteAllTextAsync(foreign, /*lang=json,strict*/ """{"device":"tablet","results":[]}""", TestContext.Current.CancellationToken);
        (await RunAsync(foreign, false)).Should().Be(1);
        output.Should().Be($"hands-on: {foreign} is of a device the checks don't have: tablet\n");

        (await RunAsync(null, false, $"{Laptop}\n")).Should().Be(1);
        output.Should().EndWith("hands-on: there is no report of Laptop\n");
    }
}
