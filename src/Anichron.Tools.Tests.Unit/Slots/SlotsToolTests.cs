using Anichron.Tools.Processes;
using Anichron.Tools.Slots;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Slots;

public sealed class SlotsToolTests : IAsyncDisposable
{
    private const string Repaint = "\u001b[H\r \u001b[J\r";
    private const string Empty = "HEAVY  0 of 3 in use, 0 waiting\n\nLIGHT  0 of 4 in use, 0 waiting\n\nLAND  0 of 1 in use, 0 waiting\n";

    private readonly QueueScene land = new(MachineLock.Land);
    private readonly StringWriter output = new();
    private readonly IConsole console = Substitute.For<IConsole>();
    private readonly ScriptedRunner runner;
    private string remoteSlots = "";
    private string program = "/runner/host";
    private Func<ProcessResult>? status;
    private int labelledIssue = 5;
    private string branch = "feat/5-board";

    public SlotsToolTests()
    {
        console.Width.Returns(80);
        runner = new ScriptedRunner(Answer);
    }

    private ProcessResult Answer(ScriptedRunner.Call call) => call.Arguments[^1] switch
    {
        "anichron.heavySlots" => ScriptedRunner.Ok("3\n"),
        "anichron.lightSlots" => ScriptedRunner.Ok("4\n"),
        "anichron.remoteSlots" => remoteSlots.Length > 0 ? ScriptedRunner.Ok(remoteSlots) : new ProcessResult(1, "", ""),
        "anichron.remoteStatus" => status is null ? new ProcessResult(1, "", "") : ScriptedRunner.Ok($"{program}\n"),
        "status" when call is { FileName: "/runner/host", WorkingDirectory: "/repo" } => status!(),
        "HEAD" => ScriptedRunner.Ok($"{branch}\n"),
        "branch.feat/5-board.anichronSince" => ScriptedRunner.Ok("2026-12-29T08:30:15Z\n"),
        _ when call.FileName == "gh" => ScriptedRunner.Ok($$$$$"""{"data":{"repository":{"issues":{"nodes":[{"number":{{{{{labelledIssue}}}}}}]},"pullRequests":{"nodes":[]}}}}"""),
        _ => ScriptedRunner.Ok($"{land.Common}\n"),
    };

    private void Queue(string machineLock, string command, bool labelled = false)
    {
        var locks = LockQueue.LocksIn(land.Common);
        Directory.CreateDirectory(LockDirectory.QueueIn(locks, machineLock));
        var owner = land.NewProcess();
        var queue = new LockDirectory(locks, machineLock);
        queue.Take(owner);
        queue.Write(new Turn(owner, TurnKind.Short, land.Now, labelled), command);
    }

    public async ValueTask DisposeAsync()
    {
        await land.DisposeAsync();
        await output.DisposeAsync();
    }

    private async Task<int> RunAsync(CancellationToken ct, params string[] arguments)
    {
        using var own = new SceneRun(land.NewProcess(), land.Running, () => { });
        return await SlotsTool.RunAsync(
            arguments, new ToolSeams(runner, "/repo", land.Clock, _ => null, output, TextWriter.Null), console, own, ct);
    }

    [Fact]
    public async Task WithoutArguments_TheBoardIsShownOnce_WithTheSlotsTheCloneSets()
    {
        await land.JoinAsync("scripts/land.sh");

        (await RunAsync(TestContext.Current.CancellationToken)).Should().Be(0);

        output.ToString().Should().Be(
            "\nHEAVY  0 of 3 in use, 0 waiting\n\nLIGHT  0 of 4 in use, 0 waiting\n\nLAND  1 of 1 in use, 0 waiting\n  ● scripts/land.sh  101-work  for 0m 00s\n");
    }

    [Fact]
    public Task AWatch_RepaintsEveryTwoSeconds_UntilASignal() => WatchAsync(Repaint);

    [Fact]
    public Task AWatchIntoAFile_AddsEachBoard()
    {
        console.IsOutputRedirected.Returns(true);

        return WatchAsync("\n");
    }

    private async Task WatchAsync(string before)
    {
        using var signal = new CancellationTokenSource();
        var watch = Task.FromResult(0);
        await QueueScene.StepAsync(() => watch = Dispatched.RunAsync("slots", (_, ct) => RunAsync(ct, "--watch"), TextWriter.Null, signal.Token));
        output.ToString().Should().Be(before + Empty);

        await land.AdvanceAsync(1.9);
        output.ToString().Should().Be(before + Empty);
        await land.AdvanceAsync(0.1);
        output.ToString().Should().Be(before + Empty + before + Empty);

        await QueueScene.StepAsync(signal.Cancel);
        (await watch).Should().Be(Dispatched.SignalCode);
    }

    [Fact]
    public async Task ARunnersSlots_AreALockOfTheirOwn_AfterTheHeavyOne_InTheOrderTheyAreServed()
    {
        remoteSlots = "2\n";
        Queue("heavy", "verify e2e");
        Queue("remote", "mutation");
        Queue("remote", "ui-mutation", labelled: true);

        await RunAsync(TestContext.Current.CancellationToken);

        output.ToString().Should().StartWith(
            "\nHEAVY  0 of 3 in use, 1 waiting\n  ○ verify e2e     waiting 0m 00s\n\nREMOTE  0 of 2 in use, 2 waiting\n  ○ ui-mutation    waiting 0m 00s  skips-queue\n  ○ mutation       waiting 0m 00s\n\nLIGHT");
    }

    [Fact]
    public async Task WhatTheRunnerSaysOfItsMachine_StandsBesideItsCounts()
    {
        remoteSlots = "2\n";
        status = () => ScriptedRunner.Ok("host on\nbox offline\n");

        await RunAsync(TestContext.Current.CancellationToken);

        output.ToString().Should().Contain("\nREMOTE  0 of 2 in use, 0 waiting, host on, box offline\n");
    }

    [Theory]
    [InlineData("", "/runner/host")]
    [InlineData("2\n", "")]
    public async Task WithoutItsSlotsOrItsProgram_TheRunnerIsNotAsked(string slots, string named)
    {
        remoteSlots = slots;
        program = named;
        status = () => ScriptedRunner.Ok("host on\n");

        await RunAsync(TestContext.Current.CancellationToken);

        runner.Calls.Should().NotContain(call => call.Arguments.Contains("status"));
        output.ToString().Should().NotContain("host on").And.NotContain("unknown");
    }

    [Fact]
    public async Task AWatch_AsksTheRunnerAgainEveryHalfMinute()
    {
        remoteSlots = "2\n";
        var asked = 0;
        status = () => ScriptedRunner.Ok($"answer {++asked}\n");
        using var signal = new CancellationTokenSource();
        var watch = Task.FromResult(0);
        await QueueScene.StepAsync(() => watch = Dispatched.RunAsync("slots", (_, ct) => RunAsync(ct, "--watch"), TextWriter.Null, signal.Token));

        await land.AdvanceAsync(29.9);
        asked.Should().Be(1);
        await land.AdvanceAsync(2.1);
        asked.Should().Be(2);
        output.ToString().Should().Contain("0 waiting, answer 1\n").And.Contain("0 waiting, answer 2\n");

        await QueueScene.StepAsync(signal.Cancel);
        (await watch).Should().Be(Dispatched.SignalCode);
    }

    [Theory]
    [InlineData(5, 0, "goes first: issue #5 has the label skips-queue")]
    [InlineData(6, 1, "counts as ordinary work: no issue or PR of it has the label skips-queue")]
    public async Task WhetherTheWorkSkipsTheQueue_IsSaid_AndIsTheExitCode(int labelled, int exitCode, string says)
    {
        labelledIssue = labelled;

        (await RunAsync(TestContext.Current.CancellationToken, "--skips-queue")).Should().Be(exitCode);

        output.ToString().Should().Be(says + Environment.NewLine);
    }

    [Theory]
    [InlineData("feat/5-board", "2026-12-29T08:30:15Z")]
    [InlineData("master", "")]
    public async Task WhenTheWorkBegan_IsPrinted_OrNothingWithoutAPlace(string checkedOut, string began)
    {
        branch = checkedOut;

        (await RunAsync(TestContext.Current.CancellationToken, "--since")).Should().Be(0);

        output.ToString().TrimEnd().Should().Be(began);
    }

    [Theory]
    [InlineData("now")]
    [InlineData("--watch", "now")]
    public async Task AnotherArgument_IsAUsageError(params string[] arguments)
    {
        var run = () => RunAsync(TestContext.Current.CancellationToken, arguments);

        (await run.Should().ThrowAsync<ToolStopException>().WithMessage("usage: scripts/slots.sh [--watch | --skips-queue | --since]")).Which.ExitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
    }
}
