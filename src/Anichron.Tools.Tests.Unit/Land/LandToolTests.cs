using Anichron.Testing.Time;
using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class LandToolTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly IGitHub gitHub = Substitute.For<IGitHub>();
    private readonly FakeGit git = new([]);
    private readonly StringWriter log = new();
    private Func<string, string?> environment = _ => null;

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync(
            "land", (seams, ct) => LandTool.RunAsync(arguments, new LandSeams(gitHub, git, timeline.Clock, environment, _ => { }, seams.Say, log), ct), log, CancellationToken.None);

    [Theory]
    [InlineData("now")]
    [InlineData("--preflight", "now")]
    public async Task LandWithArguments_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"land: usage: scripts/land.sh (from the worktree of the branch to land){Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task APreflightWithNoOpenPr_Passes()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([]);

        (await RunAsync("--preflight")).Should().Be(0);

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task APreflightWithTwoOpenPrs_RefusesThem()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([new OpenPullRequest(7, true, "master"), new OpenPullRequest(8, true, "next")]);

        (await RunAsync("--preflight")).Should().Be(2);

        log.ToString().Should().Be($"land: feature has more than one open PR (#7, #8): close all but the one to land{Environment.NewLine}");
        await gitHub.DidNotReceiveWithAnyArgs().BodyAsync(default, CancellationToken.None);
    }

    [Fact]
    public async Task APreflight_RefusesAPrIntoAnotherBranch()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([new OpenPullRequest(7, true, "next")]);

        (await RunAsync("--preflight")).Should().Be(2);

        log.ToString().Should().Be($"land: PR #7 goes into next, not master{Environment.NewLine}");
        await gitHub.DidNotReceiveWithAnyArgs().BodyAsync(default, CancellationToken.None);
    }

    private void OpenPr(string title, string body)
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([new OpenPullRequest(7, true, "master")]);
        gitHub.TitleAsync(7, Arg.Any<CancellationToken>()).Returns(title);
        gitHub.BodyAsync(7, Arg.Any<CancellationToken>()).Returns(body);
    }

    private const string shapedBody = "Closes #7.\n\n## Summary\n\n## Done\n";

    [Fact]
    public async Task APreflight_PassesAShapedPr()
    {
        OpenPr("feat(x): A thing (#7)", shapedBody);

        (await RunAsync("--preflight")).Should().Be(0);

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task APreflight_RefusesAPrThatBreaksTheShape()
    {
        OpenPr("A thing", shapedBody);

        (await RunAsync("--preflight")).Should().Be(2);

        log.ToString().Should().Be(
            $"land: not landing PR #7: the title 'A thing' is not 'type(scope): … (#N)' (.claude/docs/definition-of-done.md, \"PR shape\"){Environment.NewLine}");
    }

    [Fact]
    public async Task APreflight_RefusesARaisedBundleLimitWithoutItsReason()
    {
        OpenPr("feat(x): A thing (#7)", shapedBody);
        git.Files[$"origin/master:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '15 kB' }];";
        git.Files[$"HEAD:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '16 kB' }];";

        (await RunAsync("--preflight")).Should().Be(2);

        log.ToString().Should().Be(
            $"land: not landing PR #7: it raises the bundle limit CSS with no 'Bundle limit raised: <why>' line in its body (.claude/docs/definition-of-done.md, \"PR shape\"){Environment.NewLine}");
    }

    [Fact]
    public async Task APreflight_NamesTheShapeBeforeTheBundleLimit()
    {
        OpenPr("A thing", shapedBody);
        git.Files[$"origin/master:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '15 kB' }];";
        git.Files[$"HEAD:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '16 kB' }];";

        (await RunAsync("--preflight")).Should().Be(2);

        log.ToString().Should().Contain("the title 'A thing' is not");
    }

    [Fact]
    public async Task APreflight_StopsWhenGitCannotReadTheBundleLimits()
    {
        OpenPr("feat(x): A thing (#7)", shapedBody);
        git.ShowFails = true;

        (await RunAsync("--preflight")).Should().Be(1);

        log.ToString().Should().Be($"land: git ls-tree failed: fatal: Not a valid object name origin/master{Environment.NewLine}");
    }

    [Fact]
    public async Task APreflight_StopsWhenGitHubFails()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns<IReadOnlyList<OpenPullRequest>>(_ => throw new GitHubException("pr list", "offline", true));

        (await RunAsync("--preflight")).Should().Be(1);

        log.ToString().Should().Be($"land: gh pr list failed: offline{Environment.NewLine}");
    }

    [Theory]
    [InlineData("detached", "not on a branch")]
    [InlineData("master", "refusing to land master")]
    [InlineData("dirty", "the worktree has uncommitted or untracked files; commit them first")]
    public async Task ARefusedPreflight_ExitsTwoWithoutCallingGitHub(string worktree, string refusal)
    {
        git.Branch = worktree switch { "detached" => null, "master" => "master", _ => "feature" };
        git.Clean = worktree != "dirty";

        (await RunAsync("--preflight")).Should().Be(2);
        (await RunAsync()).Should().Be(2);

        log.ToString().Should().Be($"land: {refusal}{Environment.NewLine}land: {refusal}{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData]
    [InlineData("--preflight")]
    public async Task ASettingThatIsNoNumber_IsAUsageErrorBeforeAnything(params string[] arguments)
    {
        environment = name => name == "LAND_POLL_SECONDS" ? "soon" : null;

        var code = await RunAsync(arguments);

        code.Should().Be(2);
        log.ToString().Should().Be($"land: LAND_POLL_SECONDS must be a whole number, not 'soon'{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }
}
