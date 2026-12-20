using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Land;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit;

public sealed class ToolCommandTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly IGitHub gitHub = Substitute.For<IGitHub>();
    private readonly FakeGit git = new([]);
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly IConsole console = Substitute.For<IConsole>();
    private IProcessRunner runner = new ScriptedRunner(call => throw new InvalidOperationException($"unexpected call: {call.Line}"));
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
        => ToolCommand.RunAsync(arguments, Seams(_ => null), log, CancellationToken.None);

    private ToolSeams Seams(Func<string, string?> environment)
        => new(gitHub, git, timeline.Clock, environment, runner, "/repo", output, uiMutation, console, () => 143, _ => { });

    [Theory]
    [InlineData]
    [InlineData("merge")]
    [InlineData("--preflight")]
    public async Task AnUnknownTool_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be(
            $"usage: Anichron.Tools land [--preflight] | mutation-changed [arguments] | mutation-report <command> [<argument>...] | ui-mutation <command> [<argument>...] | dod <arguments> | next-work [arguments] | hands-on [check]{Environment.NewLine}");
    }

    [Fact]
    public async Task Dod_PassesTheRestOfTheArguments()
    {
        runner = new ScriptedRunner(call => call is { FileName: "git", WorkingDirectory: "/repo" }
            ? new ProcessResult(128, "", "not a git repository\n")
            : throw new InvalidOperationException($"unexpected call: {call.Line}"));

        (await RunAsync("dod", "check")).Should().Be(1);

        log.ToString().Should().Be($"dod: git rev-parse failed: not a git repository{Environment.NewLine}");
    }

    [Fact]
    public async Task Dod_RunsTheDodTool()
    {
        (await RunAsync("dod")).Should().Be(2);

        log.ToString().Should().Be($"dod: usage: scripts/dod.sh context <pr> | apply <pr> | check{Environment.NewLine}");
        ((ScriptedRunner)runner).Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task MutationReport_RunsTheReportToolOnTheRestOfTheArguments()
    {
        (await RunAsync("mutation-report", "artifacts")).Should().Be(0);
        (await RunAsync("mutation-report")).Should().Be(2);

        output.ToString().Should().Be($"parts=mutation-part-*{Environment.NewLine}");
        log.ToString().Should().StartWith("mutation-report: usage: mutation-report tally <report>");
    }

    [Fact]
    public async Task MutationReport_FindsTheCheckoutFromWhereTheToolStarted()
    {
        runner = new ScriptedRunner(call => call is { FileName: "git", WorkingDirectory: "/repo" }
            ? new ProcessResult(128, "", "not a git repository\n")
            : throw new InvalidOperationException($"unexpected call: {call.Line}"));
        var parts = Directory.CreateTempSubdirectory("tool-command-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(parts.FullName, "mutation-report.json"), Reports.Reports.Of("Killed").ToJsonString(), TestContext.Current.CancellationToken);

            (await RunAsync("mutation-report", "merge-parts", /*lang=json,strict*/ """[{"name":"App"}]""", parts.FullName, Path.Combine(parts.FullName, "out"))).Should().Be(1);

            log.ToString().Should().Be($"mutation-report: not in a checkout: not a git repository{Environment.NewLine}");
        }
        finally
        {
            parts.Delete(recursive: true);
        }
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

    [Theory]
    [InlineData("unknown option: --raw", "--raw")]
    [InlineData("unknown option: ready", "ready")]
    [InlineData("unknown table: nope (one of ready, design, grilling, human, no-release, ideas, noted)", "--table", "nope")]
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

    [Theory]
    [InlineData("ready")]
    [InlineData("design")]
    [InlineData("grilling")]
    [InlineData("human")]
    [InlineData("no-release")]
    [InlineData("ideas")]
    [InlineData("noted")]
    public async Task NextWork_TakesEachTable(string table)
    {
        (await RunAsync("next-work", "--table", table, "--release")).Should().Be(2);

        log.ToString().Should().StartWith($"next-work: --release needs a value{Environment.NewLine}");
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
        runner = new ScriptedRunner(call => call is { FileName: "git", WorkingDirectory: "/repo" }
            ? new ProcessResult(128, "", "not a repository")
            : throw new InvalidOperationException($"unexpected call: {call.Line}"));

        (await RunAsync("mutation-changed")).Should().Be(2);

        log.ToString().Should().Be($"not in a git repository: /repo{Environment.NewLine}");
    }

    [Fact]
    public async Task NextWork_WithAFailingCall_SaysSoAndExitsOne()
    {
        runner = new ScriptedRunner(_ => new ProcessResult(1, "", "no labels\n"));

        (await RunAsync("next-work")).Should().Be(1);

        log.ToString().Should().Be($"next-work: /repo/scripts/state-labels.sh failed: no labels{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }

    [Theory]
    [InlineData("check", "now")]
    [InlineData("now")]
    public async Task HandsOnWithAWrongArgument_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(["hands-on", .. arguments])).Should().Be(2);

        log.ToString().Should().Be($"hands-on: usage: scripts/hands-on.sh [check]{Environment.NewLine}");
    }

    private ScriptedRunner Testbed(string arities)
    {
        var scripted = new ScriptedRunner(call => call switch
        {
            { Arguments: ["arities"] } => ScriptedRunner.Ok(arities),
            { Arguments: ["status"] } => ScriptedRunner.Ok(/*lang=json,strict*/ """{"build":{},"knobs":{}}"""),
            { Arguments: ["pull"] } => new ProcessResult(1, "", ""),
            _ => ScriptedRunner.Ok(""),
        });
        runner = scripted;
        return scripted;
    }

    private static Dictionary<string, string> HandsOnEnvironment(string checks, string reports) => new()
    {
        ["HANDS_ON_CHECKS"] = checks,
        ["HANDS_ON_REPORTS"] = reports,
        ["HANDS_ON_TESTBED"] = "/fake/testbed.sh",
    };

    [Fact]
    public async Task HandsOnCheck_ValidatesTheFileTheEnvironmentNames_AgainstTheTestbedsListing()
    {
        var folder = Directory.CreateTempSubdirectory("hands-on-command-");
        try
        {
            var checks = Path.Combine(folder.FullName, "checks.json");
            await File.WriteAllTextAsync(checks, HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            var scripted = Testbed(/*lang=json,strict*/ """{"fast":0,"normal":0,"unlock":0}""");
            var environment = HandsOnEnvironment(checks, folder.FullName);

            (await ToolCommand.RunAsync(["hands-on", "check"], Seams(environment.GetValueOrDefault), log, CancellationToken.None)).Should().Be(1);

            log.ToString().Should().Be("hands-on: check session.a: [\"expire-session\",\"mira\"] is not a command a check may run (fast, normal, unlock)\n");
            scripted.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call("/fake/testbed.sh", ["arities"], "/repo", ""));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HandsOnCheck_ReadsTheRepositorysFilesByDefault()
    {
        var scripted = Testbed("{}");

        await RunAsync("hands-on", "check");

        log.ToString().Should().Be("hands-on: /repo/tools/hands-on/checks.json is not valid JSON\n");
        scripted.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HandsOn_ReadsKeysFromAPipeOrTheTerminal(bool redirected)
    {
        var folder = Directory.CreateTempSubdirectory("hands-on-command-");
        try
        {
            var checks = Path.Combine(folder.FullName, "checks.json");
            await File.WriteAllTextAsync(checks, HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            Testbed(HandsOn.FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(redirected);
            console.In.Returns(new StringReader("1\n"));
            console.KeyAvailable.Returns(true);
            console.ReadLine().Returns("1", (string?)null);
            var environment = HandsOnEnvironment(checks, folder.FullName);
            environment["HANDS_ON_TICK"] = "0.5";

            (await ToolCommand.RunAsync(["hands-on"], Seams(environment.GetValueOrDefault), log, CancellationToken.None)).Should().Be(0);

            output.ToString().Should().Contain("  1 Phone\n  2 Laptop\nDevice? Pulling the latest build:").And.EndWith("Scope? \nStopped.\n");
            console.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IConsole.ReadLine)).Should().Be(redirected ? 0 : 2);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HandsOn_EndsWithTheSignalsCode()
    {
        var folder = Directory.CreateTempSubdirectory("hands-on-command-");
        try
        {
            var checks = Path.Combine(folder.FullName, "checks.json");
            await File.WriteAllTextAsync(checks, HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            Testbed(HandsOn.FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(""));

            (await ToolCommand.RunAsync(["hands-on"], Seams(HandsOnEnvironment(checks, folder.FullName).GetValueOrDefault), log, new CancellationToken(canceled: true)))
                .Should().Be(143);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HandsOn_ResumesFromTheReportsTheEnvironmentNames()
    {
        var folder = Directory.CreateTempSubdirectory("hands-on-command-");
        try
        {
            var checks = Path.Combine(folder.FullName, "checks.json");
            await File.WriteAllTextAsync(checks, HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            var unfinished = Path.Combine(folder.FullName, "phone", "20260101T000000Z.json");
            Directory.CreateDirectory(Path.GetDirectoryName(unfinished)!);
            await File.WriteAllTextAsync(unfinished, /*lang=json,strict*/ """{"device":"phone","scope":"all","build":{},"finished":null,"results":[]}""", TestContext.Current.CancellationToken);
            Testbed(HandsOn.FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader("1\nq"));

            (await ToolCommand.RunAsync(["hands-on"], Seams(HandsOnEnvironment(checks, folder.FullName).GetValueOrDefault), log, CancellationToken.None)).Should().Be(0);

            output.ToString().Should().Contain($"Resuming {unfinished} (all).");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HandsOn_TakesItsTickFromTheEnvironment()
    {
        var folder = Directory.CreateTempSubdirectory("hands-on-command-");
        try
        {
            var checks = Path.Combine(folder.FullName, "checks.json");
            await File.WriteAllTextAsync(checks, HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            Testbed(HandsOn.FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(""));
            var environment = HandsOnEnvironment(checks, folder.FullName);
            environment["HANDS_ON_TICK"] = "0";

            (await ToolCommand.RunAsync(["hands-on"], Seams(environment.GetValueOrDefault), log, CancellationToken.None)).Should().Be(1);

            log.ToString().Should().Contain("HANDS_ON_TICK is not a number of seconds above 0: 0");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task HandsOn_FindsTheChecksReportsAndTestbedInTheCheckoutByDefault()
    {
        var root = Directory.CreateTempSubdirectory("hands-on-root-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "tools", "hands-on"));
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "tools", "hands-on", "checks.json"), HandsOn.HandsOnFixture.Text, TestContext.Current.CancellationToken);
            var unfinished = Path.Combine(root.FullName, "testbed", "reports", "phone", "20260101T000000Z.json");
            Directory.CreateDirectory(Path.GetDirectoryName(unfinished)!);
            await File.WriteAllTextAsync(unfinished, /*lang=json,strict*/ """{"device":"phone","scope":"all","build":{},"finished":null,"results":[]}""", TestContext.Current.CancellationToken);
            var scripted = Testbed(HandsOn.FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader("1\nq"));

            (await ToolCommand.RunAsync(["hands-on"], Seams(_ => null) with { WorkingDirectory = root.FullName }, log, CancellationToken.None)).Should().Be(0);

            output.ToString().Should().Contain($"Resuming {unfinished} (all).");
            scripted.Calls.Select(call => call.FileName).Distinct().Should().Equal(Path.Combine(root.FullName, "scripts", "testbed.sh"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
