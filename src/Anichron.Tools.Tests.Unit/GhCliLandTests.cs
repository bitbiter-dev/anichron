using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit;

public sealed class GhCliLandTests
{
    private const string Worktree = "/repo/wt";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly GhCli gh;
    private IReadOnlyList<string>? arguments;

    public GhCliLandTests() => gh = new GhCli(runner, Worktree);

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task OpenPullRequests_ListsTheBranchsOpenPrs()
    {
        Answers(/*lang=json,strict*/ """[{"number":7,"isDraft":true},{"number":8,"isDraft":false}]""");

        (await gh.OpenPullRequestsAsync("feature", CancellationToken.None))
            .Should().Equal(new OpenPullRequest(7, true), new OpenPullRequest(8, false));
        arguments.Should().Equal("pr", "list", "--head", "feature", "--state", "open", "--json", "number,isDraft");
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
        arguments.Should().Equal("api", "--paginate", "repos/{owner}/{repo}/issues/7/events");
    }

    [Fact]
    public async Task ReadyEvents_ReadPagesWithNothingBetweenThem()
    {
        Answers("""[{"event":"ready_for_review","created_at":"2026-11-12T09:00:00Z"}][{"event":"ready_for_review","created_at":"2026-11-13T10:00:00Z"}]""");

        (await gh.ReadyEventsAsync(7, CancellationToken.None))
            .Should().Equal(At("2026-11-12T09:00:00Z"), At("2026-11-13T10:00:00Z"));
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
        Answers(/*lang=json,strict*/ """[{"databaseId":3,"createdAt":"2026-11-13T10:00:03Z"}]""");

        (await gh.RunsAsync("ci.yml", "abc", CancellationToken.None))
            .Should().Equal(Summary(3, "2026-11-13T10:00:03Z"));
        arguments.Should().Equal(
            "run", "list", "--workflow", "ci.yml", "--commit", "abc", "--event", "pull_request", "--json", "databaseId,createdAt");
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
    public async Task RequiredChecks_ListTheirBuckets()
    {
        Answers(/*lang=json,strict*/ """[{"name":"CI gate","bucket":"pass"}]""");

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

        (await FluentActions.Awaiting(() => gh.RequiredChecksAsync(7, CancellationToken.None)).Should().ThrowAsync<GitHubException>())
            .Which.Should().Match<GitHubException>(e => e.Error.StartsWith("an answer it cannot read: ", StringComparison.Ordinal) && !e.Unreachable);
    }

    [Fact]
    public async Task RequiredChecks_NoneReportedYet_AreEmpty()
    {
        Answers("", 1, "no required checks reported on the 'feature' branch\n");

        (await gh.RequiredChecksAsync(7, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task RequiredChecks_AnyOtherFailure_Throws()
    {
        Answers("", 1, "HTTP 401: Bad credentials\n");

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

    [Fact]
    public async Task AFailedCall_ThrowsWithWhatGhPrintedAndItsCommand()
    {
        Answers("ignored", 1, "error connecting to api.github.com\n\n");

        var act = () => gh.MarkReadyAsync(7, CancellationToken.None);

        var failure = (await act.Should().ThrowAsync<GitHubException>()).Which;
        failure.Error.Should().Be("error connecting to api.github.com");
        failure.Message.Should().Be("gh pr ready failed: error connecting to api.github.com");
        failure.Command.Should().Be("pr ready");
        failure.Unreachable.Should().BeTrue();
    }

    [Fact]
    public async Task ACall_PassesTheTokenToTheProcess()
    {
        using var stop = new CancellationTokenSource();
        Answers("");

        await gh.MarkReadyAsync(7, stop.Token);

        await runner.Received(1).RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, stop.Token);
    }

    [Theory]
    [InlineData("error connecting to api.github.com")]
    [InlineData("Post \"https://api.github.com/graphql\": dial tcp: lookup api.github.com")]
    [InlineData("lookup api.github.com: no such host")]
    [InlineData("read tcp: i/o timeout")]
    [InlineData("net/http: TLS handshake timeout")]
    [InlineData("connect: connection refused")]
    [InlineData("read: Connection reset by peer")]
    [InlineData("connect: network is unreachable")]
    [InlineData("context deadline exceeded (Client.Timeout exceeded)")]
    [InlineData("unexpected EOF")]
    [InlineData("HTTP 502: Bad Gateway (https://api.github.com/graphql)")]
    [InlineData("HTTP 599")]
    [InlineData("http 500")]
    [InlineData("GraphQL: Something went wrong while executing your query on 2026-12-17T15:59:30Z. Please include `0000:1111` when reporting this issue.")]
    [InlineData("graphql: something went wrong while executing your query")]
    public void AnOutageOr5xx_IsUnreachable(string error) => GhCli.IsUnreachable(error).Should().BeTrue();

    [Theory]
    [InlineData("HTTP 401: Bad credentials (https://api.github.com/graphql)")]
    [InlineData("HTTP 50: short")]
    [InlineData("HTTP 5xx")]
    [InlineData("HTTP 422: Unprocessable")]
    [InlineData("connection closed")]
    [InlineData("GraphQL: Pull request is not mergeable")]
    [InlineData("Something went wrong while executing your query")]
    public void AnyOtherFailure_IsReachable(string error) => GhCli.IsUnreachable(error).Should().BeFalse();
}
