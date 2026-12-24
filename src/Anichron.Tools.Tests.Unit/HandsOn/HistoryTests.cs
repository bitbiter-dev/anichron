using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class HistoryTests
{
    private static Check Phone(string id, bool blocking = false) => new(id, $"Text of {id}", blocking) { Devices = ["phone"] };

    private static Area Area(string id, params IReadOnlyList<Check> checks) => new(id, $"Area {id}", "", "", "") { Checks = checks };

    private static string Result(string id, string answer, string? text = null, string? at = null)
        => new JsonObject { ["id"] = id, ["text"] = text ?? $"Text of {id}", ["answer"] = answer, ["answeredAt"] = at }.ToJsonString();

    private static RunReport Report(bool finished, params IReadOnlyList<string> results)
        => new("report.json", JsonNode.Parse($$"""{"finished":{{(finished ? "\"2026-01-01T00:00:00Z\"" : "null")}},"results":[{{string.Join(',', results)}}]}""")!.AsObject());

    private static Selection Select(string scope, params IReadOnlyList<RunReport> reports)
        => new("phone", Scope.Named(scope)!, null, new History(reports));

    private static IEnumerable<string> Asked(Selection selection, params IReadOnlyList<Check> checks)
        => selection.ChecksOf(Area("a", checks)).Select(check => check.Id);

    [Fact]
    public void All_AsksEveryCheckOfTheDevice_ThatIsCovered()
        => Asked(
            Select("all"),
            Phone("a.1"),
            Phone("a.2", blocking: true),
            Phone("a.3") with { Devices = ["laptop", "phone"] },
            Phone("a.4") with { Devices = ["laptop"] },
            Phone("a.5") with { NotCovered = true })
            .Should().Equal("a.1", "a.2", "a.3");

    [Fact]
    public void Blocking_AsksOnlyBlockingChecks()
        => Asked(Select("blocking"), Phone("a.1"), Phone("a.2", blocking: true)).Should().Equal("a.2");

    [Fact]
    public void SinceLast_AsksIssuesSkipsAndNewChecks()
        => Asked(
            Select("since-last", Report(true, Result("a.ok", "ok"), Result("a.note", "note"), Result("a.issue", "issue"), Result("a.skip", "skip"))),
            Phone("a.ok"),
            Phone("a.note"),
            Phone("a.issue"),
            Phone("a.skip"),
            Phone("a.new"))
            .Should().Equal("a.issue", "a.skip", "a.new");

    [Fact]
    public void SinceLast_AsksACheckRewrittenSinceItsLatestAnswer()
        => Asked(
            Select(
                "since-last",
                Report(true, Result("a.1", "ok", "text of a.1"), Result("a.2", "note", "Before"), Result("a.3", "ok", "Before")),
                Report(true, Result("a.3", "note"))),
            Phone("a.1"),
            Phone("a.2"),
            Phone("a.3"))
            .Should().Equal(["a.1", "a.2"], "a check is compared with the text of its latest answer, whatever that answer is");

    [Fact]
    public void SinceLast_CountsOnlyFinishedReports()
        => Asked(Select("since-last", Report(false, Result("a.1", "ok"))), Phone("a.1")).Should().Equal("a.1");

    [Fact]
    public void SinceLast_TakesTheLatestAnswer_NotTheLatestStartedReports()
        => Asked(
            Select(
                "since-last",
                Report(true, Result("a.1", "ok", at: "2026-01-03T00:05:00Z"), Result("a.2", "issue", at: "2026-01-01T00:05:00Z")),
                Report(true, Result("a.1", "issue", at: "2026-01-02T00:05:00Z"), Result("a.2", "ok", at: "2026-01-02T00:05:00Z"))),
            Phone("a.1"),
            Phone("a.2"))
            .Should().BeEmpty();

    [Fact]
    public void OfAnswersGivenAtOneTime_TheLaterReportsCounts()
        => Asked(Select("since-last", Report(true, Result("a.1", "issue")), Report(true, Result("a.1", "ok"))), Phone("a.1")).Should().BeEmpty();

    [Theory]
    [InlineData("every")]
    [InlineData(null)]
    public void AnUnknownScope_IsNone(string? name) => Scope.Named(name).Should().BeNull();

    [Fact]
    public void PickedAreas_AskNothingInTheOthers()
    {
        var selection = Select("all") with { AreaIds = ["b"] };

        selection.ChecksOf(Area("a", Phone("a.1"))).Should().BeEmpty();
        selection.ChecksOf(Area("b", Phone("b.1"))).Should().ContainSingle();
    }

    [Fact]
    public void Progress_CountsTheRunsOwnChecks()
    {
        var selection = Select("all") with { AreaIds = ["a", "c"] };

        selection.Progress([Area("a", Phone("a.1"), Phone("a.2")), Area("b", Phone("b.1")), Area("c", Phone("c.1"))], new HashSet<string> { "a.2", "b.1", "a.gone" })
            .Should().Be("all checks: 1 of 3 answered");
    }

    [Fact]
    public void Plan_PlacesEachAreaInTheRun_NumberingOnlyThoseWithChecks()
    {
        var plan = Select("blocking").Plan(
        [
            Area("a", Phone("a.1", blocking: true), Phone("a.2", blocking: true)),
            Area("b", Phone("b.1")),
            Area("c", Phone("c.1", blocking: true), Phone("c.2"), Phone("c.3", blocking: true)),
        ]);

        plan.Select(area => area.Area.Id).Should().Equal("a", "b", "c");
        plan.Select(area => area.Checks.Count).Should().Equal(2, 0, 2);
        plan[0].Heading.Should().Be("Area a (area 1 of 2)");
        plan[2].Heading.Should().Be("Area c (area 2 of 2)");
        plan[0].PlaceOf(1).Should().Be("Area a 2/2 · run 2/4");
        plan[2].PlaceOf(1).Should().Be("Area c 2/2 · run 4/4");
    }

    [Fact]
    public void NextFrom_IsTheFirstCheckWithoutAnAnswer_FromThereOn()
    {
        var area = Select("all").Plan([Area("a", Phone("a.1"), Phone("a.2"), Phone("a.3"), Phone("a.4"))])[0];
        var answered = new HashSet<string> { "a.1", "a.3" };

        area.NextFrom(0, answered).Should().Be(1);
        area.NextFrom(2, answered).Should().Be(3);
        area.NextFrom(4, answered).Should().Be(4);
    }

    [Fact]
    public void PositionOf_ACheckTheRunDoesNotAsk_IsPastTheLast()
    {
        var area = Select("all").Plan([Area("a", Phone("a.1"), Phone("a.2"))])[0];

        area.PositionOf("a.2").Should().Be(1);
        area.PositionOf("a.anything-else").Should().Be(2);
    }
}
