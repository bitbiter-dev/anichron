using Anichron.Tools.HandsOn;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class FloorTests : IDisposable
{
    private const string Device = "ios-floor-simulator";

    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "floor-");

    public void Dispose() => folder.Dispose();

    private static Check Blocking(string id) => new(id, "", id, Blocking: true) { Devices = [Device, "laptop"] };

    private static IReadOnlyList<Area> Areas => [
        new("session", "Session", "", "", "")
        {
            Steps =
            [
                new("") { Checks = [Blocking("a"), new Check("optional", "", "", Blocking: false) { Devices = [Device] }] },
                new("") { Checks = [Blocking("elsewhere") with { Devices = ["laptop"] }] },
            ],
        },
        new("home", "Home", "", "", "") { Steps = [new("") { Checks = [Blocking("b"), Blocking("never-asked") with { NotCovered = true }] }] },
    ];

    private static string Build(string? api, string? worker)
        => $$$"""{"api":{"image":"api","revision":{{{Quoted(api)}}}},"worker":{"image":"worker","revision":{{{Quoted(worker)}}}}}""";

    private static string Quoted(string? text) => text is null ? "null" : $"\"{text}\"";

    private static string Answered(string id, string answer, string build = "\"build\":null", string at = "2026-01-01T00:00:00Z")
        => $$"""{"id":"{{id}}","answer":"{{answer}}","blocking":true,{{build}},"answeredAt":"{{at}}"}""";

    private static string On(string commit) => $"\"build\":{Build(commit, commit)}";

    private void Report(string name, string results, string build = "null", string finished = "\"2026-01-02T00:00:00Z\"", string device = Device)
    {
        Directory.CreateDirectory(Path.Combine(folder.Path, device));
        File.WriteAllText(
            Path.Combine(folder.Path, device, $"{name}.json"),
            $$"""{"build":{{build}},"started":"2026-01-01T00:00:00Z","finished":{{finished}},"results":[{{results}}]}""");
    }

    private string Read() => Floor.Read(Areas, new ReportFolder(folder.Path));

    [Fact]
    public void ACommitWithEveryBlockingCheckAnswered_HasNeitherFindingNorGap()
    {
        Report("1", $"{Answered("a", "ok", On("abc"))},{Answered("b", "ok", On("abc"))}");

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":[],"unanswered":[]}]""");
    }

    [Fact]
    public void AFindingAndAMissingAnswer_AreNamed_InTheChecksOrder()
    {
        Report("1", Answered("b", "finding", On("abc")));
        Report("2", $"{Answered("b", "finding", On("def"))},{Answered("a", "finding", On("def"))}");

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":["b"],"unanswered":["a"]},{"commit":"def","findings":["a","b"],"unanswered":[]}]""");
    }

    [Fact]
    public void TheLatestAnswerOnTheCommitCounts_AcrossReports()
    {
        Report("1", $"{Answered("a", "ok", On("abc"), "2026-01-03T00:00:00Z")},{Answered("b", "ok", On("abc"))}");
        Report("2", $"{Answered("a", "finding", On("abc"), "2026-01-02T00:00:00Z")},{Answered("b", "finding", On("abc"), "2026-01-02T00:00:00Z")}");
        Report("3", Answered("b", "ok", On("def"), "2026-01-04T00:00:00Z"));

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":["b"],"unanswered":[]},{"commit":"def","findings":[],"unanswered":["a"]}]""");
    }

    [Fact]
    public void ASkip_IsNoAnswer_AndHidesNone()
    {
        Report("1", $"{Answered("a", "skip", On("abc"))},{Answered("b", "finding", On("abc"))},{Answered("b", "skip", On("abc"), "2026-01-02T00:00:00Z")}");

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":["b"],"unanswered":["a"]}]""");
    }

    [Fact]
    public void AFindingAskedAgain_CountsByItsNewAnswer_OnTheBuildItWasAskedOn()
    {
        const string later = "2026-01-02T00:00:00Z";
        var verifies = $"\"verifies\":\"2026-01-01T00:00:00Z\",{On("abc")}";
        Report("1", $"{Answered("a", "finding", On("abc"))},{Answered("b", "ok", On("abc"))}");
        Report("2", $"{Answered("a", "ok", verifies, later)},{Answered("b", "finding", verifies, later)}");

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":["b"],"unanswered":[]}]""");
    }

    [Theory]
    [InlineData("abc", "def")]
    [InlineData("abc", null)]
    [InlineData(null, null)]
    [InlineData("", "")]
    public void AnAnswerOnImagesOfNoOneCommit_CountsForNone(string? api, string? worker)
    {
        Report("1", Answered("a", "ok", $"\"build\":{Build(api, worker)}"));

        Read().Should().Be("[]");
    }

    [Fact]
    public void AResultWithoutABuild_TakesItsReports_ButAnUnreadOneDoesNot()
    {
        Report("1", $"{Answered("a", "ok", "\"knobs\":null")},{Answered("b", "ok")}", Build("abc", "abc"));

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":[],"unanswered":["b"]}]""");
    }

    [Fact]
    public void OnlyFinishedReportsOfTheFloorSimulator_AndItsBlockingChecks_Count()
    {
        Report("1", Answered("a", "ok", On("abc")), finished: "null");
        Report("2", Answered("a", "ok", On("abc")), device: "laptop");
        Report("3", $"{Answered("optional", "ok", On("abc"))},{Answered("elsewhere", "ok", On("abc"))},{Answered("never-asked", "ok", On("abc"))}");

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":[],"unanswered":["a","b"]}]""", "the third report is finished");
    }

    [Fact]
    public void AFinishedReportWithoutAnAnswer_NamesItsCommit()
    {
        Report("1", "", Build("abc", "abc"));
        Report("2", Answered("a", "skip", On("def")));

        Read().Should().Be(/*lang=json,strict*/ """[{"commit":"abc","findings":[],"unanswered":["a","b"]},{"commit":"def","findings":[],"unanswered":["a","b"]}]""");
    }

    [Fact]
    public void WithoutABlockingCheckOnTheSimulator_ItStops()
    {
        Report("1", Answered("a", "ok", On("abc")));
        IReadOnlyList<Area> areas = [new("session", "Session", "", "", "") { Steps = [new("") { Checks = [Blocking("a") with { Devices = ["laptop"] }] }] }];

        FluentActions.Invoking(() => Floor.Read(areas, new ReportFolder(folder.Path)))
            .Should().Throw<ToolStopException>().WithMessage("no blocking check is asked on the device ios-floor-simulator");
    }

    [Fact]
    public void WithoutReports_ThereIsNoCommit() => Read().Should().Be("[]");
}
