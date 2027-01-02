using Anichron.Testing.Time;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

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

    private Task<int> RunAsync(params string[] arguments) => RunAsync(arguments, gitHub, (work, token) => work(_ => Task.CompletedTask, token), CancellationToken.None);

    private Task<int> RunAsync(string[] arguments, IGitHub on, InLandTurn inTurn, CancellationToken signal)
        => Dispatched.RunAsync(
            "land", (seams, ct) => LandTool.RunAsync(arguments, new LandSeams(_ => on, _ => git, timeline.Clock, environment, _ => { }, inTurn, seams.Say, log), ct), log, signal);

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
    public async Task LandWithArguments_IsAUsageError_WhateverTheSettings()
    {
        environment = _ => "soon";

        (await RunAsync("now")).Should().Be(2);

        log.ToString().Should().StartWith("land: usage: ");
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

    [Fact]
    public async Task APreflight_TakesNoTurn()
    {
        gitHub.OpenPullRequestsAsync("feature", Arg.Any<CancellationToken>()).Returns([]);

        (await RunAsync(["--preflight"], gitHub, (_, _) => throw new InvalidOperationException("took a turn"), CancellationToken.None)).Should().Be(0);
    }

    [Fact]
    public async Task ALanding_ReadsTheBranchAgainOnceItHasItsTurn()
    {
        var code = await RunAsync(
            [],
            gitHub,
            (work, token) =>
            {
                git.Branch = "master";
                return work(_ => Task.CompletedTask, token);
            },
            CancellationToken.None);

        code.Should().Be(2);
        log.ToString().Should().Be($"land: refusing to land master{Environment.NewLine}");
    }

    [Fact]
    public async Task ASignalWhileWaiting_LeavesTheQueue_AndTouchesNoPr()
    {
        await using var scene = new QueueScene(MachineLock.Land);
        var holder = await scene.JoinAsync("holder");
        using var signal = new CancellationTokenSource();
        var landing = Task.FromResult(0);
        await QueueScene.StepAsync(() => landing = RunAsync([], gitHub, scene.Turn(), signal.Token));
        scene.Owners.Should().HaveCount(2);

        await QueueScene.StepAsync(signal.Cancel);

        (await landing).Should().Be(Dispatched.SignalCode);
        scene.Owners.Should().Equal(holder.Owner);
        gitHub.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ASignalWhileLanding_MakesThePrADraftAgain_BeforeItLeavesTheQueue()
    {
        await using var scene = new QueueScene(MachineLock.Land);
        using var signal = new CancellationTokenSource(TimeSpan.FromMinutes(1), timeline.Clock);
        List<string> events = [];
        var worktree = new FakeGit(events);
        var pullRequest = new FakeGitHub(worktree, timeline, events, signal) { Pending = { [3] = 5 }, PendingStep = TimeSpan.FromMinutes(1) };
        var ownersAtTheEnd = 0;
        var turn = scene.Turn();

        var code = await Dispatched.RunAsync(
            "land",
            (seams, ct) => LandTool.RunAsync(
                [],
                new LandSeams(
                    _ => pullRequest,
                    _ => worktree,
                    timeline.Clock,
                    name => name == "LAND_POLL_SECONDS" ? "0" : null,
                    _ => { },
                    (work, token) => turn(
                        async (note, inner) =>
                        {
                            try
                            {
                                return await work(note, inner);
                            }
                            finally
                            {
                                ownersAtTheEnd = scene.Owners.Count;
                            }
                        },
                        token),
                    seams.Say,
                    log),
                ct),
            log,
            signal.Token);

        code.Should().Be(Dispatched.SignalCode);
        events.Should().ContainInOrder("draft", "cancel 3");
        ownersAtTheEnd.Should().Be(1);
        scene.Owners.Should().BeEmpty();
    }

    [Fact]
    public async Task ALanding_QueuesUnderTheLandLock_NamingItsWorktree()
    {
        using var common = new ScratchDirectory(Path.GetTempPath(), "land-tool-");
        var command = Path.Combine(common.Path, "anichron-locks", "land.queue", $"{Environment.ProcessId}.command");
        string? queuedAs = null;
        var runner = new ScriptedRunner(call =>
        {
            if (call.Arguments.Contains("ps"))
                return ScriptedRunner.Ok($"{Environment.ProcessId} Sun Dec 27 18:54:20 2026\n");
            if (call.Arguments.Contains("--git-common-dir"))
                return ScriptedRunner.Ok($"{common.Path}\n");
            if (!call.Arguments.Contains("symbolic-ref"))
                return ScriptedRunner.Ok("/repo\n");
            queuedAs = File.Exists(command) ? File.ReadAllText(command) : null;
            return new ProcessResult(1, "", "");
        });

        var code = await ToolCommand.RunAsync(
            ["land"], new ToolSeams(runner, "/repo", timeline.Clock, _ => null, log, log), () => Dispatched.SignalCode, CancellationToken.None);

        code.Should().Be(2);
        queuedAs.Should().Be("scripts/land.sh in /repo\n");
        File.Exists(command).Should().BeFalse();
    }

    [Fact]
    public async Task ACallThatNeverAnswers_IsEndedAfterItsSetting()
    {
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => ScriptedRunner.Ok(call.ArgAt<IReadOnlyList<string>>(1).Contains("symbolic-ref") ? "feature\n" : ""));
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var never = new TaskCompletionSource<ProcessResult>();
            var ct = call.ArgAt<CancellationToken>(3);
            ct.Register(() => never.TrySetCanceled(ct));
            return never.Task;
        });
        var refusing = ToolCommand.RunAsync(
            ["land", "--preflight"],
            new ToolSeams(runner, "/repo", timeline.Clock, name => name == "LAND_CALL_SECONDS" ? "5" : null, log, log),
            () => Dispatched.SignalCode,
            CancellationToken.None);

        timeline.Clock.Advance(TimeSpan.FromSeconds(5));

        (await refusing.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken)).Should().Be(1);
        log.ToString().Should().Be($"land: gh pr list failed: no answer within 5s{Environment.NewLine}");
    }
}
