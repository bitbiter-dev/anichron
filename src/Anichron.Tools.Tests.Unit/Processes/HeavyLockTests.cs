using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class HeavyLockTests
{
    private static readonly Dictionary<string, string> environment = new() { ["TMPDIR"] = "/tmp/own" };

    private readonly ScriptedRunner runner = new(_ => new ProcessResult(3, "tested\n", ""));

    /// <summary>The running build, which holds the tool that waits.</summary>
    public static string Tools => typeof(ToolCommand).Assembly.Location;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<int> RunAsync(TurnKind kind, TextWriter? output)
        => HeavyLock.RunAsync(runner, kind, "the tests", ["dotnet", "test"], "/repo/src", environment, output, Ct);

    private void RanInATurn(string kind)
    {
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("dotnet", [Tools, "heavy-turn", kind, "the tests", "dotnet", "test"], "/repo/src", ""));
        runner.Environments.Should().ContainSingle().Which.Should().BeSameAs(environment);
    }

    [Fact]
    public async Task ACommand_RunsInATurnOnThisProcesssOutput()
    {
        (await RunAsync(TurnKind.Short, null)).Should().Be(3);

        RanInATurn("short");
        runner.Attached.Should().Be(1);
    }

    [Fact]
    public async Task ACommandWithAnOutput_IsStreamedThere()
    {
        await using var output = new StringWriter();

        (await RunAsync(TurnKind.Sweep, output)).Should().Be(3);

        RanInATurn("sweep");
        runner.Attached.Should().Be(0);
        output.ToString().Should().Be("tested\n");
    }

    [Fact]
    public async Task TheQueue_IsWhereItsRunsTakeTheirTickets()
    {
        await using var scene = new QueueScene(HeavyLock.Of(2));

        await scene.JoinAsync("run");

        HeavyLock.QueueIn(scene.Common).Should().Be(scene.Folder);
        Directory.Exists(scene.Folder).Should().BeTrue();
    }

    private static Task<MachineLock> LockAsync(ProcessResult config)
        => HeavyLock.LockAsync(
            new GitCli(new ScriptedRunner(call => call.Arguments.Contains("config") ? config : ScriptedRunner.Ok("/repo\n")), "/repo", TextWriter.Null), Ct);

    [Fact]
    public async Task ACloneWithoutTheSetting_HasTwoSlots()
        => (await LockAsync(new ProcessResult(1, "", ""))).Should().Be(new MachineLock("heavy", 2));

    [Theory]
    [InlineData("1", 1)]
    [InlineData("3", 3)]
    public async Task AClonesSetting_IsItsNumberOfSlots(string value, int slots)
        => (await LockAsync(ScriptedRunner.Ok($"{value}\n"))).Should().Be(new MachineLock("heavy", slots));

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("two")]
    [InlineData("")]
    public async Task ASettingThatIsNoNumberOfSlots_StopsTheRun(string value)
        => (await FluentActions.Awaiting(() => LockAsync(ScriptedRunner.Ok($"{value}\n"))).Should().ThrowAsync<ToolStopException>())
            .WithMessage($"anichron.heavySlots in the git config is \"{value}\", not a whole number of at least 1");

    [Fact]
    public async Task AConfigThatCannotBeRead_StopsTheRun()
        => (await FluentActions.Awaiting(() => LockAsync(new ProcessResult(128, "", "fatal: bad config line 1\n"))).Should().ThrowAsync<GitException>())
            .WithMessage("git config failed: fatal: bad config line 1");
}
