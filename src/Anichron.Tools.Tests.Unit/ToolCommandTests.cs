using Anichron.Testing.Time;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Land;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class ToolCommandTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly IGitHub gitHub = Substitute.For<IGitHub>();
    private readonly FakeGit git = new([]);
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private IProcessRunner runner = new ScriptedRunner(call => throw new InvalidOperationException($"unexpected call: {call.Line}"));

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => ToolCommand.RunAsync(arguments, Seams(_ => null), log, CancellationToken.None);

    private ToolSeams Seams(Func<string, string?> environment)
        => new(gitHub, git, timeline.Clock, environment, runner, "/repo", output);

    [Theory]
    [InlineData]
    [InlineData("merge")]
    [InlineData("--preflight")]
    public async Task AnUnknownTool_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"usage: Anichron.Tools land [--preflight] | next-work [arguments]{Environment.NewLine}");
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
            Seams(name => name == "LAND_POLL_SECONDS" ? "soon" : null),
            log,
            CancellationToken.None);

        code.Should().Be(2);
        log.ToString().Should().Be($"land: LAND_POLL_SECONDS must be a whole number, not 'soon'{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("unknown option: --raw", "--raw")]
    [InlineData("unknown option: ready", "ready")]
    [InlineData("unknown table: nope", "--table", "nope")]
    [InlineData("--release needs a value", "--table", "ready", "--release")]
    [InlineData("--milestone needs a value", "--milestone")]
    [InlineData("--table needs a value", "--table")]
    public async Task NextWorkWithAWrongArgument_IsAUsageErrorBeforeAnyCall(string error, params string[] arguments)
    {
        (await RunAsync(["next-work", .. arguments])).Should().Be(2);

        log.ToString().Should().Be(
            $"next-work: {error}{Environment.NewLine}"
            + $"usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]... [--table <name>]...{Environment.NewLine}");
        ((ScriptedRunner)runner).Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task NextWork_PrintsTheReport_Filtered()
    {
        runner = new ScriptedRunner(call => call switch
        {
            { FileName: "/repo/scripts/state-labels.sh" } => ScriptedRunner.Ok("ready-for-agent\n"),
            { FileName: "/repo/scripts/issue-readiness.sh" } => ScriptedRunner.Ok(""),
            { FileName: "git" } => ScriptedRunner.Ok(""),
            { FileName: "gh", Arguments: ["api", "graphql", ..] } => ScriptedRunner.Ok(
                /*lang=json,strict*/ """
                {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
                  {"number":7,"title":"Seven","body":"","author":null,"milestone":{"title":"Epic"},"issueDependenciesSummary":{"blockedBy":0,"blocking":0},"parent":null,
                   "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"alpha"}]},
                   "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}},
                  {"number":8,"title":"Eight","body":"","author":null,"milestone":{"title":"Other"},"issueDependenciesSummary":{"blockedBy":0,"blocking":0},"parent":null,
                   "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"beta"}]},
                   "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}}]}}}}
                """),
            { FileName: "gh", Arguments: ["api", ..] } => ScriptedRunner.Ok("[]"),
            _ => ScriptedRunner.Ok("[]"),
        });

        (await RunAsync("next-work", "--release", "alpha", "--release", "beta", "--milestone", "Epic", "--table", "ready")).Should().Be(0);

        output.ToString().Should().Be("""
            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #7 | Seven | alpha | ready; Epic, not in its order |

            1 issue.

            **Also noted:** none.

            """);
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task NextWork_WithAFailingCall_SaysSoAndExitsOne()
    {
        runner = new ScriptedRunner(_ => new ProcessResult(1, "", "no labels\n"));

        (await RunAsync("next-work")).Should().Be(1);

        log.ToString().Should().Be($"next-work: /repo/scripts/state-labels.sh failed: no labels{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }
}
