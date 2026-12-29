using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class GitHubPortTests
{
    private const string Worktree = "/repo/wt";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly GitHubPort gh;
    private IReadOnlyList<string>? arguments;

    public GitHubPortTests() => gh = new GitHubPort(new GhCli(runner, Worktree));

    private void MasterRequires(string checks)
        => runner.RunAsync("gh", Arg.Is<IReadOnlyList<string>>(args => string.Join(' ', args) == "api repos/{owner}/{repo}/branches/master"), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "{\"name\":\"master\",\"protection\":{\"required_status_checks\":{\"contexts\":" + checks + "}}}", ""));

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task OpenPullRequests_ListsTheBranchsOpenPrs_AndNoForks()
    {
        Answers(/*lang=json,strict*/ """[{"number":6,"isDraft":false,"baseRefName":"master","isCrossRepository":true},{"number":7,"isDraft":true,"baseRefName":"master","isCrossRepository":false},{"number":8,"isDraft":false,"baseRefName":"next","isCrossRepository":false}]""");

        (await gh.OpenPullRequestsAsync("feature", CancellationToken.None))
            .Should().Equal(new OpenPullRequest(7, true, "master"), new OpenPullRequest(8, false, "next"));
        arguments.Should().Equal("pr", "list", "--head", "feature", "--state", "open", "--limit", "1000", "--json", "number,isDraft,baseRefName,isCrossRepository");
    }

    [Fact]
    public async Task Body_ReadsThePrBody()
    {
        Answers(/*lang=json,strict*/ """{"body":"## Done\r\n"}""");

        (await gh.BodyAsync(7, CancellationToken.None)).Should().Be("## Done\r\n");
        arguments.Should().Equal("pr", "view", "7", "--json", "body");
    }

    [Fact]
    public async Task Title_ReadsThePrTitle()
    {
        Answers(/*lang=json,strict*/ """{"title":"feat(x): A thing (#7)"}""");

        (await gh.TitleAsync(7, CancellationToken.None)).Should().Be("feat(x): A thing (#7)");
        arguments.Should().Equal("pr", "view", "7", "--json", "title");
    }

    [Fact]
    public async Task View_ReadsTheStateAndHead()
    {
        Answers(/*lang=json,strict*/ """{"state":"OPEN","isDraft":false,"headRefOid":"abc","mergeStateStatus":"CLEAN"}""");

        var view = await gh.ViewAsync(7, CancellationToken.None);

        view.Should().Be(new PullRequestView("OPEN", false, "abc", "CLEAN"));
        arguments.Should().Equal("pr", "view", "7", "--json", "state,isDraft,headRefOid,mergeStateStatus");
    }

    [Fact]
    public async Task MarkReady_MarksThePrReady()
    {
        Answers("");

        await gh.MarkReadyAsync(7, CancellationToken.None);

        arguments.Should().Equal("pr", "ready", "7");
    }

    [Fact]
    public async Task MarkDraft_MakesThePrADraft()
    {
        Answers("");

        await gh.MarkDraftAsync(7, CancellationToken.None);

        arguments.Should().Equal("pr", "ready", "7", "--undo");
    }

    [Fact]
    public async Task ReadyEvents_AreTheReadyForReviewTimesOfEveryPage()
    {
        Answers("""
            [{"event":"ready_for_review","created_at":"2026-11-12T09:00:00Z"},{"event":"labeled","created_at":"2026-11-13T09:59:00Z"}]
            [{"event":"ready_for_review","created_at":"2026-11-13T10:00:00Z"}]
            """);

        (await gh.ReadyEventsAsync(7, CancellationToken.None))
            .Should().Equal(At("2026-11-12T09:00:00Z"), At("2026-11-13T10:00:00Z"));
        arguments.Should().Equal("api", "--paginate", "repos/{owner}/{repo}/issues/7/events?per_page=100");
    }

    [Theory]
    [InlineData("[{", "?*")]
    [InlineData("null", "null")]
    [InlineData("[null]", "null in a list*")]
    [InlineData(/*lang=json,strict*/ """[{"event":"ready_for_review","created_at":"soon"}]""", "?*")]
    public async Task ReadyEventsItCannotRead_FailWithoutBlamingTheNetwork(string answer, string reason)
    {
        Answers(answer);

        var read = () => gh.ReadyEventsAsync(7, CancellationToken.None);

        var failure = (await read.Should().ThrowAsync<GitHubException>()).Which;
        failure.Should().Match<GitHubException>(e => !e.Unreachable && e.Command == "api --paginate");
        failure.Error.Should().Match("an answer it cannot read: " + reason);
    }

    [Fact]
    public async Task Runs_ListThePullRequestRunsOfAWorkflowOnACommit()
    {
        Answers(/*lang=json,strict*/ """[{"databaseId":3,"status":"in_progress","createdAt":"2026-11-13T10:00:03Z"}]""");

        (await gh.RunsAsync("ci.yml", "abc", CancellationToken.None))
            .Should().Equal(new WorkflowRunSummary(3, "in_progress", At("2026-11-13T10:00:03Z")));
        arguments.Should().Equal(
            "run", "list", "--workflow", "ci.yml", "--commit", "abc", "--event", "pull_request", "--json", "databaseId,status,createdAt");
    }

    [Fact]
    public async Task Run_ReadsItsStatusAndJobs()
    {
        Answers(/*lang=json,strict*/ """
            {"status":"in_progress","conclusion":"","url":"https://ci/3","createdAt":"2026-11-13T10:00:03Z",
             "jobs":[{"name":"Changes","status":"completed","conclusion":"success"}]}
            """);

        (await gh.RunAsync(3, CancellationToken.None)).Should().BeEquivalentTo(new WorkflowRun(
            "in_progress", "", "https://ci/3", At("2026-11-13T10:00:03Z"), [new WorkflowJob("Changes", "completed", "success")]));
        arguments.Should().Equal("run", "view", "3", "--json", "status,conclusion,url,jobs,createdAt");
    }

    [Fact]
    public async Task CancelRun_CancelsTheRun()
    {
        Answers("");

        await gh.CancelRunAsync(3, CancellationToken.None);

        arguments.Should().Equal("run", "cancel", "3");
    }

    [Fact]
    public async Task RequiredChecks_ListTheirBuckets()
    {
        Answers(/*lang=json,strict*/ """[{"name":"CI gate","bucket":"pass"}]""");
        MasterRequires(/*lang=json,strict*/ """["CI gate"]""");

        (await gh.RequiredChecksAsync(7, CancellationToken.None)).Should().Equal(new RequiredCheck("CI gate", "pass"));
        arguments.Should().Equal("pr", "checks", "7", "--required", "--json", "name,bucket");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """[{"name":"CI gate"}]""")]
    [InlineData(/*lang=json,strict*/ """[{"name":"CI gate","bucket":null}]""")]
    [InlineData("[null]")]
    public async Task RequiredChecks_LackingAField_FailWithoutBlamingTheNetwork(string answer)
    {
        Answers(answer);
        MasterRequires(/*lang=json,strict*/ """["CI gate"]""");

        (await FluentActions.Awaiting(() => gh.RequiredChecksAsync(7, CancellationToken.None)).Should().ThrowAsync<GitHubException>())
            .Which.Should().Match<GitHubException>(e => e.Command == "pr checks" && e.Error.StartsWith("an answer it cannot read: ", StringComparison.Ordinal) && !e.Unreachable);
    }

    [Fact]
    public async Task RequiredChecks_OneNotReportedYet_IsPending()
    {
        Answers(/*lang=json,strict*/ """[{"name":"CodeQL","bucket":"pass"}]""");
        MasterRequires(/*lang=json,strict*/ """["CodeQL","CI gate"]""");

        (await gh.RequiredChecksAsync(7, CancellationToken.None))
            .Should().Equal(new RequiredCheck("CodeQL", "pass"), new RequiredCheck("CI gate", "pending"));
    }

    [Fact]
    public async Task RequiredChecks_NoneReportedYet_AreAllPending()
    {
        Answers("", 1, "no required checks reported on the 'feature' branch\n");
        MasterRequires(/*lang=json,strict*/ """["CI gate"]""");

        (await gh.RequiredChecksAsync(7, CancellationToken.None)).Should().Equal(new RequiredCheck("CI gate", "pending"));
    }

    [Fact]
    public async Task RequiredChecks_AnyOtherFailure_Throws()
    {
        Answers("", 1, "HTTP 401: Bad credentials\n");
        MasterRequires(/*lang=json,strict*/ """["CI gate"]""");

        var act = () => gh.RequiredChecksAsync(7, CancellationToken.None);

        (await act.Should().ThrowAsync<GitHubException>()).Which.Command.Should().Be("pr checks");
    }

    [Fact]
    public async Task Merge_SquashMergesAtTheHead()
    {
        Answers("");

        await gh.MergeAsync(7, "abc", CancellationToken.None);

        arguments.Should().Equal("pr", "merge", "7", "--squash", "--match-head-commit", "abc");
    }
}
