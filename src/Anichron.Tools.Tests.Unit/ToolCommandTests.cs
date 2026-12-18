using Anichron.Testing.Time;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Land;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit;

public sealed class ToolCommandTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly IGitHub gitHub = Substitute.For<IGitHub>();
    private readonly FakeGit git = new([]);
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly string directory = Path.GetTempPath();
    private readonly UiMutationSeams uiMutation = NoUiMutation;

    /// <summary>UI mutation seams that answer nothing.</summary>
    internal static UiMutationSeams NoUiMutation
        => new(Substitute.For<IRepository>(), Substitute.For<IActions>(), Substitute.For<IUiScripts>());

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => ToolCommand.RunAsync(
            arguments, Seams(_ => null), log, CancellationToken.None);

    private ToolSeams Seams(Func<string, string?> environment)
        => new(runner, directory, output, new LandSeams(gitHub, git, timeline.Clock, environment, _ => { }), uiMutation);

    [Theory]
    [InlineData]
    [InlineData("merge")]
    [InlineData("--preflight")]
    public async Task AnUnknownTool_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be(
            $"usage: Anichron.Tools land [--preflight] | mutation-changed [arguments] | ui-mutation <command> [<argument>...] | dod <arguments>{Environment.NewLine}");
    }

    [Fact]
    public async Task Dod_PassesTheRestOfTheArguments()
    {
        runner.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), directory, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(128, "", "not a git repository\n"));

        (await RunAsync("dod", "check")).Should().Be(1);

        log.ToString().Should().Be($"dod: git rev-parse failed: not a git repository{Environment.NewLine}");
    }

    [Fact]
    public async Task Dod_RunsTheDodTool()
    {
        (await RunAsync("dod")).Should().Be(2);

        log.ToString().Should().Be($"dod: usage: scripts/dod.sh context <pr> | apply <pr> | check{Environment.NewLine}");
        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("land", "now")]
    [InlineData("land", "--preflight", "now")]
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

        (await RunAsync("land", "--preflight")).Should().Be(0);

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task APreflightWithTwoOpenPrs_LeavesThemToLanding()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([new OpenPullRequest(7, true), new OpenPullRequest(8, true)]);

        (await RunAsync("land", "--preflight")).Should().Be(0);

        await gitHub.DidNotReceiveWithAnyArgs().BodyAsync(default, CancellationToken.None);
    }

    private void OpenPr(string title, string body)
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([new OpenPullRequest(7, true)]);
        gitHub.TitleAsync(7, Arg.Any<CancellationToken>()).Returns(title);
        gitHub.BodyAsync(7, Arg.Any<CancellationToken>()).Returns(body);
    }

    private const string shapedBody = "Closes #7.\n\n## Summary\n\n## Done\n";

    [Fact]
    public async Task APreflight_PassesAShapedPr()
    {
        OpenPr("feat(x): A thing (#7)", shapedBody);

        (await RunAsync("land", "--preflight")).Should().Be(0);

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task APreflight_RefusesAPrThatBreaksTheShape()
    {
        OpenPr("A thing", shapedBody);

        (await RunAsync("land", "--preflight")).Should().Be(2);

        log.ToString().Should().Be(
            $"land: not landing PR #7: the title 'A thing' is not 'type(scope): … (#N)' (.claude/docs/definition-of-done.md, \"PR shape\"){Environment.NewLine}");
    }

    [Fact]
    public async Task APreflight_RefusesARaisedBundleLimitWithoutItsReason()
    {
        OpenPr("feat(x): A thing (#7)", shapedBody);
        git.Files[$"origin/master:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '15 kB' }];";
        git.Files[$"HEAD:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '16 kB' }];";

        (await RunAsync("land", "--preflight")).Should().Be(2);

        log.ToString().Should().Be(
            $"land: not landing PR #7: it raises the bundle limit CSS with no 'Bundle limit raised: <why>' line in its body (.claude/docs/definition-of-done.md, \"PR shape\"){Environment.NewLine}");
    }

    [Fact]
    public async Task APreflight_NamesTheShapeBeforeTheBundleLimit()
    {
        OpenPr("A thing", shapedBody);
        git.Files[$"origin/master:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '15 kB' }];";
        git.Files[$"HEAD:{PullRequestShape.SizeLimit}"] = "export default [{ name: 'CSS', limit: '16 kB' }];";

        (await RunAsync("land", "--preflight")).Should().Be(2);

        log.ToString().Should().Contain("the title 'A thing' is not");
    }

    [Fact]
    public async Task APreflight_StopsWhenGitHubFails()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns<IReadOnlyList<OpenPullRequest>>(_ => throw new GitHubException("pr list", "offline", true));

        (await RunAsync("land", "--preflight")).Should().Be(1);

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

        (await RunAsync("land", "--preflight")).Should().Be(2);
        (await RunAsync("land")).Should().Be(2);

        log.ToString().Should().Be($"land: {refusal}{Environment.NewLine}land: {refusal}{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("land")]
    [InlineData("land", "--preflight")]
    public async Task ASettingThatIsNoNumber_IsAUsageErrorBeforeAnything(params string[] arguments)
    {
        var code = await ToolCommand.RunAsync(
            arguments,
            Seams(name => name == "LAND_POLL_SECONDS" ? "soon" : null),
            log,
            CancellationToken.None);

        code.Should().Be(2);
        log.ToString().Should().Be($"land: LAND_POLL_SECONDS must be a whole number, not 'soon'{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task UiMutation_RunsItsCommandWithTheRestOfTheArguments()
    {
        uiMutation.Repository.RootAsync().Returns("/repo");
        uiMutation.Repository.HeadTreeAsync().Returns("tree");

        (await RunAsync("ui-mutation", "artifacts", "--pr", "7")).Should().Be(0);

        output.ToString().Should().EndWith($"run=ui-mutation-run-7{Environment.NewLine}");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task MutationChanged_RunsWithTheRestOfTheArguments()
    {
        (await RunAsync("mutation-changed", "--nope")).Should().Be(2);

        log.ToString().Should().Be($"unknown option: --nope{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task MutationChanged_RunsInTheWorkingDirectoryAndPrintsToTheOutput()
    {
        runner.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), directory, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(128, "", "not a repository"));

        (await RunAsync("mutation-changed")).Should().Be(2);

        log.ToString().Should().Be($"not in a git repository: {directory}{Environment.NewLine}");
    }
}
