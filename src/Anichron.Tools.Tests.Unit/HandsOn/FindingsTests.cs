using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary>Which findings of a report are asked again, and why the others are not.</summary>
public sealed class FindingsTests
{
    private const string Run = "20260101T000000Z.json";
    private const string Early = "2026-01-01T00:01:00Z";
    private const string Late = "2026-01-02T00:00:00Z";
    private const string Later = "2026-01-03T00:00:00Z";

    private readonly Dictionary<int, FindingIssue> issues = [];
    private readonly IHandsOnGitHub gitHub = Substitute.For<IHandsOnGitHub>();
    private readonly FakeHandsOnGit git = new();
    private string build = Build("api1", "worker1");

    public FindingsTests()
    {
        gitHub.IssueAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            await Task.Yield();
            return issues.TryGetValue(call.Arg<int>(), out var issue) ? issue : throw new GitHubException("issue view", "no such host", unreachable: true);
        });
        git.Commits["api1"] = ["fix1", "fix2"];
        git.Commits["worker1"] = ["fix1"];
    }

    private static string Build(string? api, string? worker)
        => new JsonObject { ["api"] = new JsonObject { ["revision"] = api }, ["worker"] = new JsonObject { ["revision"] = worker } }.ToJsonString();

    private static JsonObject Result(string id, string answer = "issue", string at = Early, int? issue = null, string? dropped = null, string? verifies = null)
    {
        var result = new JsonObject { ["id"] = id, ["answer"] = answer, ["answeredAt"] = at };
        if (issue is not null)
            result["issue"] = issue;
        if (dropped is not null)
            result["dropped"] = dropped;
        if (verifies is not null)
            result["verifies"] = verifies;
        return result;
    }

    private static RunReport Report(string name, string? verifies, params IReadOnlyList<JsonObject> results)
        => new(Path.Combine("reports", "phone", name), new JsonObject { ["verifies"] = verifies, ["results"] = new JsonArray([.. results]) });

    private async Task<string[]> SortedAsync(RunReport report, bool all = false, params IReadOnlyList<RunReport> others)
        => [.. (await new FindingSorter(gitHub, git, JsonNode.Parse(build)).SortAsync(Finding.Of(report, [report, .. others]), all, TestContext.Current.CancellationToken))
            .Select(sorted => $"{sorted.Finding.Result.Id}: {sorted.NotAsked ?? "asked"}")];

    [Fact]
    public async Task TheFindings_AreTheIssuesAndNotes_AndASkipWithAnIssue()
    {
        issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix1"]);

        (await SortedAsync(Report(
            Run, null, Result("a.issue"), Result("a.note", "note"), Result("a.ok", "ok"), Result("a.skip", "skip"), Result("a.undone", "skip", issue: 1), Result("a.anything-else", "note"))))
            .Should().Equal("a.issue: asked", "a.note: asked", "a.undone: asked", "a.anything-else: asked");
    }

    [Fact]
    public async Task AFindingWithAnIssue_IsAsked_OnceTheBuildHasEveryFix()
    {
        issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix1"]);
        issues[2] = new FindingIssue(2, "t", FindingIssueState.Closed, ["fix1", "fix2"]);
        issues[3] = new FindingIssue(3, "t", FindingIssueState.Closed, []);
        issues[4] = new FindingIssue(4, "t", FindingIssueState.Open, ["fix1"]);
        issues[5] = new FindingIssue(5, "t", FindingIssueState.NotPlanned, ["fix1"]);
        var report = Report(Run, null, Result("a.1", issue: 1), Result("a.2", issue: 2), Result("a.3", issue: 3), Result("a.4", issue: 4), Result("a.5", issue: 5));

        (await SortedAsync(report)).Should().Equal(
            "a.1: asked",
            "a.2: #2's fix is not in the build",
            "a.3: #3 was closed without a merged pull request",
            "a.4: #4 is open",
            "a.5: #5 is closed as not planned");
        git.Calls[0].Should().Be("fetch", "a fix may be newer than the checkout");
        (await SortedAsync(report, all: true)).Should().Equal("a.1: asked", "a.2: asked", "a.3: asked", "a.4: asked", "a.5: asked");
    }

    [Theory]
    [InlineData(null, "worker1")]
    [InlineData("api1", null)]
    public async Task AServiceOfNoKnownCommit_HasNoFix(string? api, string? worker)
    {
        issues[1] = new FindingIssue(1, "t", FindingIssueState.Closed, ["fix1"]);
        build = Build(api, worker);

        (await SortedAsync(Report(Run, null, Result("a.1", issue: 1)))).Should().Equal("a.1: #1's fix is not in the build");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADroppedFixedOrAskedAgainFinding_IsNeverAsked(bool all)
        => (await SortedAsync(
            Report(Run, null, Result("a.dropped", dropped: "as meant"), Result("a.fixed"), Result("a.again"), Result("a.anything-else", "note")),
            all,
            Report("2.json", Run, Result("a.fixed", "ok", Late, verifies: Early)),
            Report("3.json", null, Result("a.again", "ok", Late), Result("a.anything-else", "note", Late))))
            .Should().Equal("a.dropped: dropped: as meant", "a.fixed: fixed", "a.again: asked again since", "a.anything-else: asked");

    [Fact]
    public async Task OnlyALaterAnswerOfARun_IsAskedAgain()
        => (await SortedAsync(
            Report(Run, null, Result("a.before", at: Late), Result("a.skipped"), Result("a.verified")),
            false,
            Report("2.json", null, Result("a.before", "ok"), Result("a.skipped", "skip", Late)),
            Report("3.json", "other.json", Result("a.verified", "issue", Late, verifies: "2025-01-01T00:00:00Z"))))
            .Should().Equal("a.before: asked", "a.skipped: asked", "a.verified: asked");

    [Fact]
    public async Task AFindingsLatestVerification_Decides_WhateverTheReportsOrder()
        => (await SortedAsync(
            Report(Run, null, Result("a.fixed"), Result("a.there"), Result("a.anything-else", "note"), Result("a.anything-else", "note", Late)),
            false,
            Report("2.json", Run, Result("a.fixed", "ok", Later, verifies: Early), Result("a.there", "issue", Later, verifies: Early), Result("a.anything-else", "ok", Later, verifies: Late)),
            Report("3.json", Run, Result("a.fixed", "issue", Late, verifies: Early), Result("a.gone", "ok", Late, verifies: Early)),
            Report("4.json", "other.json", Result("a.there", "ok", "2026-01-04T00:00:00Z", verifies: Early))))
            .Should().Equal("a.fixed: fixed", "a.there: asked", "a.anything-else: asked", "a.anything-else: fixed");

    [Fact]
    public void AStillThereFinding_HasTheIssueAndDropRecordedOnItLast()
    {
        var report = Report(Run, null, Result("a.new", issue: 1), Result("a.own", issue: 2), Result("a.dropped", issue: 3));
        var verify = Report(
            "2.json", Run, Result("a.new", at: Late, issue: 9, verifies: Early), Result("a.own", at: Late, verifies: Early), Result("a.dropped", at: Late, dropped: "no", verifies: Early));

        var findings = Finding.Of(report, [report, verify]);

        findings.Select(finding => finding.Issue).Should().Equal(9, 2, 3);
        findings.Select(finding => finding.Dropped).Should().Equal(null, null, "no");
    }

    [Fact]
    public async Task AnIssueOfSeveralFindings_IsAskedForOnce()
    {
        issues[1] = new FindingIssue(1, "t", FindingIssueState.Open, []);

        await SortedAsync(Report(Run, null, Result("a.1", issue: 1), Result("a.2", issue: 1)));

        await gitHub.Received(1).IssueAsync(1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithoutGitHub_ItStopsAndNamesAll()
        => (await FluentActions.Awaiting(() => SortedAsync(Report(Run, null, Result("a.1", issue: 1)))).Should().ThrowAsync<ToolStopException>())
            .WithMessage("gh issue view failed: no such host\nverify --all asks every finding without its issue's state");

    [Fact]
    public async Task WithoutGitHub_AllAsksWithTheIssueUnknown_AndTriesItOnce()
    {
        (await SortedAsync(Report(Run, null, Result("a.1", issue: 1), Result("a.2", issue: 1)), all: true)).Should().Equal("a.1: asked", "a.2: asked");

        await gitHub.Received(1).IssueAsync(1, Arg.Any<CancellationToken>());
    }
}
