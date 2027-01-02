using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class HistoryTests
{
    private const string Built = "b1";

    private readonly FakeHandsOnGit git = new();

    private static Check Phone(string id, bool blocking = false) => new(id, $"Do {id}", $"See {id}", blocking) { Devices = ["phone"] };

    private static Area Area(string id, params IReadOnlyList<Check> checks) => new(id, $"Area {id}", "", "", "") { Steps = [.. checks.Select(check => new Step(check.Do) { Checks = [check] })] };

    private static Condition Condition(string id) => new(id, $"Condition {id}", "", "");

    private static Checklist Checklist(params IReadOnlyList<Area> areas) => new([], [Condition("x"), Condition("y")], areas);

    private static string Result(
        string id, string answer, string? action = null, string? see = null, string? at = null, string? needs = null, string? dropped = null, string? verifies = null, JsonObject? build = null)
    {
        var result = new JsonObject
        {
            ["id"] = id,
            ["do"] = action ?? $"Do {id}",
            ["see"] = see ?? $"See {id}",
            ["answer"] = answer,
            ["answeredAt"] = at,
            ["needs"] = needs,
            ["dropped"] = dropped,
            ["verifies"] = verifies,
        };
        if (build is not null)
            result["build"] = build;
        return result.ToJsonString();
    }

    private static string On(string? api, string? worker, string id = "a.1") => Result(id, "ok", build: Build(api, worker));

    private static string Dropped(string id, string answer, string? verifies = null, string? at = null)
        => Result(id, answer, at: at, dropped: "as designed", verifies: verifies);

    private static JsonObject Build(string? api, string? worker)
        => new() { ["api"] = new JsonObject { ["revision"] = api }, ["worker"] = new JsonObject { ["revision"] = worker } };

    private static RunReport Report(bool finished, params IReadOnlyList<string> results)
        => new("report.json", JsonNode.Parse($$"""{"build":{{Build(Built, Built).ToJsonString()}},"finished":{{(finished ? "\"2026-01-01T00:00:00Z\"" : "null")}},"results":[{{string.Join(',', results)}}]}""")!.AsObject());

    /// <summary>Commits an area file whose checks have <paramref name="refs"/> each.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="refs">Each check's id and refs.</param>
    private void Commits(string commit, params (string Id, string[] Refs)[] refs)
    {
        var files = HandsOnFixture.Files();
        files.Index["areas"] = new JsonArray("home");
        files.Areas.Remove("session");
        files.Areas["home"]!["steps"] = new JsonArray([.. refs.Select(check => StepWith(check.Id, check.Refs))]);
        git.Checks[commit] = files.AtCommit(commit);
    }

    private static JsonNode StepWith(string id, string[] refs)
    {
        var step = HandsOnFixture.Step(id);
        if (refs.Length > 0)
            step["refs"] = RunReport.Listed(refs);
        return step;
    }

    private async Task<Selection> SelectAsync(string scope, params IReadOnlyList<RunReport> reports)
    {
        if (!git.Checks.ContainsKey(Built))
            Commits(Built, [.. reports.SelectMany(report => report.Results).Select(result => (result.Id, Array.Empty<string>())).DistinctBy(check => check.Id)]);
        return new("phone", Scope.Named(scope)!, null, await History.ReadAsync(reports, new CheckArchive(git), TestContext.Current.CancellationToken));
    }

    private static IEnumerable<string> Asked(Selection selection, params IReadOnlyList<Check> checks)
        => selection.ChecksOf(Area("a", checks)).Select(check => check.Id);

    [Fact]
    public async Task All_AsksEveryCheckOfTheDevice_ThatIsCovered()
        => Asked(
            await SelectAsync("all"),
            Phone("a.1"),
            Phone("a.2", blocking: true),
            Phone("a.3") with { Devices = ["laptop", "phone"] },
            Phone("a.4") with { Devices = ["laptop"] },
            Phone("a.5") with { NotCovered = true })
            .Should().Equal("a.1", "a.2", "a.3");

    [Fact]
    public async Task Blocking_AsksOnlyBlockingChecks()
        => Asked(await SelectAsync("blocking"), Phone("a.1"), Phone("a.2", blocking: true)).Should().Equal("a.2");

    [Fact]
    public async Task SinceLast_AsksFindingsSkipsAndNewChecks()
        => Asked(
            await SelectAsync("since-last", Report(true, Result("a.ok", "ok"), Result("a.finding", "finding"), Result("a.skip", "skip"))),
            Phone("a.ok"),
            Phone("a.finding"),
            Phone("a.skip"),
            Phone("a.new"))
            .Should().Equal("a.finding", "a.skip", "a.new");

    [Fact]
    public async Task SinceLast_TakesAFixedFindingAsPassed_AStillThereOneAsAnIssue_AndASkippedOneAsUnasked()
    {
        static string Verified(string id, string answer)
            => Result(id, answer, at: "2026-01-02T00:00:00Z", verifies: "2026-01-01T00:00:01Z");

        Asked(
            await SelectAsync(
                "since-last",
                Report(true, Result("a.fixed", "finding", at: "2026-01-01T00:00:01Z"), Result("a.there", "finding", at: "2026-01-01T00:00:01Z"), Result("a.skipped", "ok", at: "2026-01-01T00:00:01Z"), Result("a.open", "finding", at: "2026-01-01T00:00:01Z")),
                Report(true, Verified("a.fixed", "ok"), Verified("a.there", "finding"), Verified("a.skipped", "skip"), Verified("a.open", "skip"))),
            Phone("a.fixed"),
            Phone("a.there"),
            Phone("a.skipped"),
            Phone("a.open"))
            .Should().Equal("a.there", "a.open");
    }

    [Fact]
    public async Task SinceLast_AsksACheckRewrittenSinceItsLatestAnswer()
        => Asked(
            await SelectAsync(
                "since-last",
                Report(true, Result("a.1", "ok", action: "do a.1"), Result("a.2", "ok", see: "Before"), Result("a.3", "ok", "Before"), /*lang=json,strict*/ """{"id":"a.4","text":"Before the split","answer":"ok"}"""),
                Report(true, Result("a.3", "ok"))),
            Phone("a.1"),
            Phone("a.2"),
            Phone("a.3"),
            Phone("a.4"))
            .Should().Equal(["a.1", "a.2", "a.4"], "a check is compared with what its latest answer was given to, whatever that answer is");

    [Fact]
    public async Task SinceLast_AsksACheckMovedToAnotherConditionSinceItsLatestAnswer()
    {
        static string Under(string id, string needs)
            => Result(id, "ok", needs: needs);

        Asked(
            await SelectAsync("since-last", Report(true, Under("a.same", "x"), Under("a.other", "x"), Under("a.none", "x"), Result("a.gained", "ok"))),
            Phone("a.same") with { Needs = "x" },
            Phone("a.other") with { Needs = "y" },
            Phone("a.none"),
            Phone("a.gained") with { Needs = "x" })
            .Should().Equal("a.other", "a.none", "a.gained");
    }

    [Fact]
    public async Task SinceLast_AsksACheckWhoseRefsChangedSinceTheBuildItWasAnsweredOn()
    {
        Commits(Built, ("a.1", ["#1", "#2"]), ("a.2", ["#1"]), ("a.3", ["#1", "#2"]), ("a.4", []));

        Asked(
            await SelectAsync("since-last", Report(true, Result("a.1", "ok"), Result("a.2", "ok"), Result("a.3", "ok"), Result("a.4", "ok"))),
            Phone("a.1") with { Refs = ["#2", "#1"] },
            Phone("a.2") with { Refs = ["#1", "#2"] },
            Phone("a.3") with { Refs = ["#1"] },
            Phone("a.4"))
            .Should().Equal("a.2", "a.3");
    }

    [Theory]
    [InlineData("same", "same", false)]
    [InlineData("other", "same", true)]
    [InlineData("same", "other", true)]
    [InlineData(null, "same", true)]
    [InlineData("same", null, true)]
    [InlineData("unknown", "unknown", true)]
    [InlineData("old-form", "old-form", true)]
    [InlineData("damaged", "damaged", true)]
    [InlineData("without-it", "without-it", true)]
    public async Task SinceLast_ComparesTheRefsAtBothRevisions_AndAsksWhenItCannot(string? api, string? worker, bool asked)
    {
        Commits("same", ("a.1", ["#1"]));
        Commits("other", ("a.1", ["#2"]));
        Commits("without-it", ("a.2", ["#1"]));
        git.Checks["old-form"] = new CommittedChecks("old-form", "[]", new Dictionary<string, string>());
        git.Checks["damaged"] = git.Checks["same"] with { Commit = "damaged", Areas = new Dictionary<string, string> { ["home"] = "{" } };

        Asked(await SelectAsync("since-last", Report(true, On(api, worker))), Phone("a.1") with { Refs = ["#1"] })
            .Should().HaveCount(asked ? 1 : 0);
    }

    [Fact]
    public async Task ADroppedAnswer_IsSettled_UntilItsCheckOrItsFeatureChanges()
    {
        Commits(Built, ("a.finding", []), ("a.skip", []), ("a.rewritten", []), ("a.changed", []));

        Asked(
            await SelectAsync("since-last", Report(true, Dropped("a.finding", "finding"), Dropped("a.skip", "skip"), Dropped("a.rewritten", "finding"), Dropped("a.changed", "finding"))),
            Phone("a.finding"),
            Phone("a.skip"),
            Phone("a.rewritten") with { See = "See it anew" },
            Phone("a.changed") with { Refs = ["#3"] })
            .Should().Equal("a.rewritten", "a.changed");
    }

    [Fact]
    public async Task AFindingDroppedOnTheSkipThatVerifiesIt_IsSettled()
        => Asked(
            await SelectAsync(
                "since-last",
                Report(true, Result("a.1", "finding", at: "2026-01-01T00:00:01Z")),
                Report(true, Dropped("a.1", "skip", "2026-01-01T00:00:01Z", "2026-01-02T00:00:00Z"))),
            Phone("a.1"))
            .Should().BeEmpty();

    [Fact]
    public async Task AFindingStillThereWhenVerified_IsSettledOnceTheFindingItVerifiesIsDropped()
        => Asked(
            await SelectAsync(
                "since-last",
                Report(true, Dropped("a.dropped", "finding", at: "2026-01-01T00:00:01Z"), Result("a.open", "finding", at: "2026-01-01T00:00:01Z"), Dropped("a.earlier", "finding", at: "2025-12-01T00:00:00Z")),
                Report(true, StillThere("a.dropped"), StillThere("a.open"), StillThere("a.earlier"))),
            Phone("a.dropped"),
            Phone("a.open"),
            Phone("a.earlier"))
            .Should().Equal(["a.open", "a.earlier"], "a drop settles only the finding it was recorded on");

    private static string StillThere(string id) => Result(id, "finding", at: "2026-01-02T00:00:00Z", verifies: "2026-01-01T00:00:01Z");

    [Fact]
    public async Task ANewFinding_IsNotSettledByADropRecordedOnAnEarlierAnswerWithoutATime()
        => Asked(
            await SelectAsync("since-last", Report(true, Dropped("a.1", "finding")), Report(true, Result("a.1", "finding", at: "2026-01-02T00:00:00Z"))),
            Phone("a.1"))
            .Should().Equal("a.1");

    [Fact]
    public async Task ARevision_IsReadOnce()
    {
        Commits("x", ("a.1", []), ("a.2", []));

        await SelectAsync("since-last", Report(true, On("x", "x"), On("x", "x", "a.2")), Report(true, On("x", "x")));

        git.Calls.Should().Equal("checks x");
    }

    [Fact]
    public async Task SinceLast_CountsOnlyFinishedReports()
        => Asked(await SelectAsync("since-last", Report(false, Result("a.1", "ok"))), Phone("a.1")).Should().Equal("a.1");

    [Fact]
    public async Task SinceLast_TakesTheLatestAnswer_NotTheLatestStartedReports()
        => Asked(
            await SelectAsync(
                "since-last",
                Report(true, Result("a.1", "ok", at: "2026-01-03T00:05:00Z"), Result("a.2", "finding", at: "2026-01-01T00:05:00Z")),
                Report(true, Result("a.1", "finding", at: "2026-01-02T00:05:00Z"), Result("a.2", "ok", at: "2026-01-02T00:05:00Z"))),
            Phone("a.1"),
            Phone("a.2"))
            .Should().BeEmpty();

    [Fact]
    public async Task OfAnswersGivenAtOneTime_TheLaterReportsCounts()
        => Asked(await SelectAsync("since-last", Report(true, Result("a.1", "finding")), Report(true, Result("a.1", "ok"))), Phone("a.1")).Should().BeEmpty();

    [Theory]
    [InlineData("every")]
    [InlineData(null)]
    public void AnUnknownScope_IsNone(string? name) => Scope.Named(name).Should().BeNull();

    [Fact]
    public async Task PickedAreas_AskNothingInTheOthers()
    {
        var selection = await SelectAsync("all") with { AreaIds = ["b"] };

        selection.ChecksOf(Area("a", Phone("a.1"))).Should().BeEmpty();
        selection.ChecksOf(Area("b", Phone("b.1"))).Should().ContainSingle();
    }

    [Fact]
    public async Task Progress_CountsTheRunsOwnChecks()
    {
        var selection = await SelectAsync("all") with { AreaIds = ["a", "c"] };

        selection.Progress([Area("a", Phone("a.1"), Phone("a.2")), Area("b", Phone("b.1")), Area("c", Phone("c.1"))], new HashSet<string> { "a.2", "b.1", "a.gone" })
            .Should().Be("all checks: 1 of 3 answered");
    }

    [Fact]
    public async Task Plan_PlacesEachAreasLegInTheRun_NumberingOnlyThoseWithChecks()
    {
        var legs = (await SelectAsync("blocking")).Plan(Checklist(
            Area("a", Phone("a.1", blocking: true), Phone("a.2", blocking: true)),
            Area("b", Phone("b.1")),
            Area("c", Phone("c.1", blocking: true), Phone("c.2"), Phone("c.3", blocking: true))));

        legs.Select(leg => leg.Area.Id).Should().Equal("a", "b", "c");
        legs.Select(leg => leg.Checks.Count).Should().Equal(2, 0, 2);
        legs[0].Heading.Should().Be("Area a (area 1 of 2)");
        legs[2].Heading.Should().Be("Area c (area 2 of 2)");
        legs[0].PlaceOf(1).Should().Be("Area a 2/2 · run 2/4");
        legs[2].PlaceOf(1).Should().Be("Area c 2/2 · run 4/4");
    }

    [Fact]
    public async Task Plan_PutsChecksThatNeedACondition_InALegPerConditionAndArea_AfterTheAreas()
    {
        var legs = (await SelectAsync("all")).Plan(Checklist(
            Area("a", Phone("a.1"), Phone("a.y") with { Needs = "y" }, Phone("a.x") with { Needs = "x" }),
            Area("b", Phone("b.1")),
            Area("c", Phone("c.x") with { Needs = "x" })));

        legs.Select(leg => $"{leg.Condition?.Id}/{leg.Area.Id}: {string.Join(' ', leg.Checks.Select(check => check.Id))}")
            .Should().Equal("/a: a.1", "/b: b.1", "/c: ", "x/a: a.x", "x/c: c.x", "y/a: a.y");
        legs.Select(leg => $"{leg.Number} of {leg.AreaCount}, {leg.Before} of {leg.Total}")
            .Should().Equal("1 of 2, 0 of 5", "2 of 2, 1 of 5", "2 of 2, 2 of 5", "1 of 2, 2 of 5", "2 of 2, 3 of 5", "1 of 1, 4 of 5");
        legs[4].Heading.Should().Be("Condition x, Area c (area 2 of 2)");
    }

    [Fact]
    public async Task CasesOf_AStep_AreThoseOfItsChecksInTheLeg()
    {
        var step = new Step("Do")
        {
            Checks = [Phone("a.1") with { Cases = ["one", "two"] }, Phone("a.2") with { Cases = ["two", "three"] }, Phone("a.x") with { Cases = ["four"], Needs = "x" }],
        };

        var legs = (await SelectAsync("all")).Plan(Checklist(new Area("a", "", "", "", "") { Steps = [step] }));

        legs[0].CasesOf(legs[0].StepOf(legs[0].Checks[1])).Should().Equal("one", "two", "three");
        legs[1].CasesOf(step).Should().Equal("four");
    }

    [Fact]
    public async Task FirstWithout_IsTheFirstCheckWithoutAnAnswer_OrPastTheLast()
    {
        var leg = (await SelectAsync("all")).Plan(Checklist(Area("a", Phone("a.1"), Phone("a.2"), Phone("a.3"), Phone("a.4"))))[0];

        leg.FirstWithout(new HashSet<string> { "a.1", "a.3" }).Should().Be(1);
        leg.FirstWithout(new HashSet<string> { "a.1", "a.2", "a.3", "a.4" }).Should().Be(4);
    }

    [Fact]
    public async Task PositionOf_ACheckTheLegDoesNotAsk_IsPastTheLast()
    {
        var leg = (await SelectAsync("all")).Plan(Checklist(Area("a", Phone("a.1"), Phone("a.2"))))[0];

        leg.PositionOf("a.2").Should().Be(1);
        leg.PositionOf("a.anything-else").Should().Be(2);
    }
}
