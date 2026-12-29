using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class GhCliTests
{
    private const string Worktree = "/repo/wt";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly GhCli gh;
    private IReadOnlyList<string>? arguments;

    public GhCliTests() => gh = new GhCli(runner, Worktree);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task Run_IsWhatGhPrinted_InTheWorkingDirectory()
    {
        Answers("printed\n");

        (await gh.RunAsync(["pr", "ready", "7"], Ct)).Should().Be("printed\n");
        arguments.Should().Equal("pr", "ready", "7");
    }

    [Fact]
    public async Task AFailedCall_ThrowsWithWhatGhPrintedAndItsCommand()
    {
        Answers("ignored", 1, "error connecting to api.github.com\n\n");

        var failure = (await FluentActions.Awaiting(() => gh.RunAsync(["pr", "ready", "7"], Ct)).Should().ThrowAsync<GitHubException>()).Which;

        failure.Error.Should().Be("error connecting to api.github.com");
        failure.Message.Should().Be("gh pr ready failed: error connecting to api.github.com");
        failure.Command.Should().Be("pr ready");
        failure.Unreachable.Should().BeTrue();
    }

    [Fact]
    public async Task AFailedCallGitHubAnswered_IsReachable()
    {
        Answers("", 1, "HTTP 404: Not Found\n");

        (await FluentActions.Awaiting(() => gh.RunAsync(["api", "x"], Ct)).Should().ThrowAsync<GitHubException>())
            .Which.Unreachable.Should().BeFalse();
    }

    [Fact]
    public async Task ACall_PassesTheTokenToTheProcess()
    {
        using var stop = new CancellationTokenSource();
        Answers("");

        await gh.RunAsync(["pr", "ready", "7"], stop.Token);
        await gh.SucceedsAsync(["run", "download", "7"], stop.Token);

        await runner.Received(2).RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, stop.Token);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Succeeds_IsWhetherGhExitedCleanly_NeverThrowing(int exitCode, bool succeeded)
    {
        Answers("", exitCode, "no artifact\n");

        (await gh.SucceedsAsync(["run", "download", "500"], Ct)).Should().Be(succeeded);
        arguments.Should().Equal("run", "download", "500");
    }

    [Fact]
    public async Task RunWithBody_PassesTheBodyInAFile_AndRemovesIt()
    {
        string? written = null;
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                arguments = call.Arg<IReadOnlyList<string>>();
                written = File.ReadAllText(arguments[^1]);
                return new ProcessResult(0, "", "");
            });

        await gh.RunWithBodyAsync(["pr", "edit", "42"], "## Done\n", Ct);

        arguments.Should().HaveCount(5).And.StartWith(["pr", "edit", "42", "--body-file"]);
        Path.GetFileName(arguments[^1]).Should().Be("body.md");
        written.Should().Be("## Done\n");
        Directory.Exists(Path.GetDirectoryName(arguments[^1])).Should().BeFalse();
    }

    [Fact]
    public async Task RunWithBody_RemovesTheFile_WhenGhFails()
    {
        Answers("", 1, "nope\n");

        await FluentActions.Awaiting(() => gh.RunWithBodyAsync(["pr", "edit", "42"], "x", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("gh pr edit failed: nope");
        Directory.Exists(Path.GetDirectoryName(arguments![^1])).Should().BeFalse();
    }

    [Fact]
    public async Task Json_ReadsTheAnswerWithTheOptionsGiven()
    {
        Answers(/*lang=json,strict*/ """{"run_started_at":"t"}""");

        (await gh.JsonAsync<RunStart>(["api", "x"], GhCli.SnakeCase, Ct)).Should().Be(new RunStart("t"));
    }

    [Fact]
    public async Task CamelCase_ReadsCamelCaseNames()
    {
        Answers(/*lang=json,strict*/ """{"runStartedAt":"t"}""");

        (await gh.JsonAsync<RunStart>(["run", "view"], GhCli.CamelCase, Ct)).Should().Be(new RunStart("t"));
    }

    [Fact]
    public async Task AMissingField_IsNamedInTheError()
    {
        Answers("{}");

        (await FluentActions.Awaiting(() => gh.JsonAsync<RunStart>(["run", "view"], GhCli.CamelCase, Ct)).Should().ThrowAsync<GitHubException>())
            .Which.Error.Should().Contain("runStartedAt");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """[{"runStartedAt":null}]""", "*runStartedAt*")]
    [InlineData("[null]", "*null in a list*")]
    public async Task ANullItDoesNotAllow_IsAnAnswerItCannotRead(string answer, string error)
    {
        Answers(answer);

        (await FluentActions.Awaiting(() => gh.JsonAsync<List<RunStart>>(["run", "list"], GhCli.CamelCase, Ct)).Should().ThrowAsync<GitHubException>())
            .Which.Error.Should().Match(error);
    }

    private sealed record RunStart(string RunStartedAt);

    [Theory]
    [InlineData("null", "an answer it cannot read: null")]
    [InlineData("not json", "an answer it cannot read: *")]
    public async Task AnAnswerItCannotRead_IsOneFromAReachedGitHub(string answer, string error)
    {
        Answers(answer);

        var failure = (await FluentActions.Awaiting(() => gh.JsonAsync<RunStart>(["api", "x", "y"], GhCli.CamelCase, Ct)).Should().ThrowAsync<GitHubException>()).Which;

        failure.Command.Should().Be("api x");
        failure.Unreachable.Should().BeFalse();
        failure.Error.Should().Match(error);
    }

    [Theory]
    [InlineData("[1][2]")]
    [InlineData("[1]\n[2]\n")]
    [InlineData("  [1]  \n\n [2]")]
    public async Task Pages_AreEachJsonValuePrinted_WithNothingOrBlanksBetween(string answer)
    {
        Answers(answer);

        (await gh.PagesAsync<List<int>>(["api", "--paginate"], GhCli.SnakeCase, Ct)).Select(page => page.Single()).Should().Equal(1, 2);
    }

    [Theory]
    [InlineData("[{")]
    [InlineData("[\"one\"]")]
    [InlineData("[null]")]
    [InlineData("[1]null")]
    public async Task APageItCannotRead_IsOneFromAReachedGitHub(string answer)
    {
        Answers(answer);

        (await FluentActions.Awaiting(() => gh.PagesAsync<List<int>>(["api", "--paginate"], GhCli.SnakeCase, Ct))
            .Should().ThrowAsync<GitHubException>())
            .Which.Should().Match<GitHubException>(e =>
                !e.Unreachable && e.Command == "api --paginate" && e.Error.StartsWith("an answer it cannot read: ", StringComparison.Ordinal));
    }

    [Fact]
    public void AnArgument_IsTheNumber() => GhCli.Argument(12345).Should().Be("12345");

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

    [Fact]
    public async Task ACallPastItsLimit_IsEndedAndCountsAsUnreachable()
    {
        await using var timeline = new Timeline();
        var ended = false;
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, Arg.Any<CancellationToken>()).Returns(call =>
        {
            var never = new TaskCompletionSource<ProcessResult>();
            var ct = call.ArgAt<CancellationToken>(3);
            ct.Register(() => ended = never.TrySetCanceled(ct));
            return never.Task;
        });
        var asking = new GhCli(runner, Worktree, new CallLimit(TimeSpan.FromSeconds(120), timeline.Clock)).RunAsync(["pr", "view", "7"], Ct);

        timeline.Clock.Advance(TimeSpan.FromSeconds(119));
        ended.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        ended.Should().BeTrue();
        var failure = (await FluentActions.Awaiting(() => asking.WaitAsync(Timeline.DefaultSilenceLimit, Ct)).Should().ThrowAsync<GitHubException>()).Which;
        failure.Message.Should().Be("gh pr view failed: no answer within 120s");
        failure.Unreachable.Should().BeTrue();
    }

    [Fact]
    public async Task ASignalWithinTheLimit_IsNoAnswerOfGitHub()
    {
        await using var timeline = new Timeline();
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, Arg.Any<CancellationToken>())
            .Returns(call => Task.FromCanceled<ProcessResult>(call.ArgAt<CancellationToken>(3)));
        var limited = new GhCli(runner, Worktree, new CallLimit(TimeSpan.FromSeconds(120), timeline.Clock));

        await FluentActions.Awaiting(() => limited.RunAsync(["pr", "view", "7"], new CancellationToken(canceled: true)))
            .Should().ThrowAsync<OperationCanceledException>();
    }
}
