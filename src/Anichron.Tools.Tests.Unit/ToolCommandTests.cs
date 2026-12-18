using Anichron.Testing.Time;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Land;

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

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => ToolCommand.RunAsync(arguments, new ToolSeams(gitHub, git, timeline.Clock, _ => null, runner, directory, output), log, CancellationToken.None);

    [Theory]
    [InlineData]
    [InlineData("merge")]
    [InlineData("--preflight")]
    public async Task AnUnknownTool_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"usage: Anichron.Tools land [--preflight] | mutation-changed [arguments] | dod <arguments>{Environment.NewLine}");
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
    public async Task APreflightThatPasses_ExitsZeroWithoutCallingGitHub()
    {
        (await RunAsync("land", "--preflight")).Should().Be(0);

        log.ToString().Should().BeEmpty();
        gitHub.ReceivedCalls().Should().BeEmpty();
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
            new ToolSeams(gitHub, git, timeline.Clock, name => name == "LAND_POLL_SECONDS" ? "soon" : null, runner, directory, output),
            log,
            CancellationToken.None);

        code.Should().Be(2);
        log.ToString().Should().Be($"land: LAND_POLL_SECONDS must be a whole number, not 'soon'{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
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
