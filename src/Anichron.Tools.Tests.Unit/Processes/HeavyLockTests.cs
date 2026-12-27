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
        => HeavyLock.RunAsync(runner, kind, ["dotnet", "test"], "/repo/src", environment, output, Ct);

    private void RanInATurn(string kind)
    {
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("dotnet", [Tools, "heavy-turn", kind, "dotnet", "test"], "/repo/src", ""));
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
        await using var scene = new QueueScene(HeavyLock.Lock);

        await scene.JoinAsync("run");

        HeavyLock.QueueIn(scene.Common).Should().Be(scene.Folder);
        Directory.Exists(scene.Folder).Should().BeTrue();
    }
}
