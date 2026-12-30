using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class ProcessTableTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheRunningProcesses_AreNamedByTheirStart_AndThisOneIsAlwaysAsked()
    {
        var own = Environment.ProcessId;
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok($"    7 Sun Dec  7 08:49:33 2026    \n{own} Sun Dec 27 18:54:20 2026\n"));
        var table = new ProcessTable(runner);

        var running = await table.RunningAsync([7, 8, own], Ct);

        table.Own.Should().Be(own);
        running.Should().BeEquivalentTo(new Dictionary<int, string> { [7] = "7@Sun_Dec_7_08:49:33_2026_", [own] = $"{own}@Sun_Dec_27_18:54:20_2026" });
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("env", ["LC_ALL=C", "TZ=UTC", "ps", "-o", "pid=,lstart=", "-p", $"7,8,{own}"], "/", ""));
    }

    [Fact]
    public async Task APsThatDoesNotListThisProcess_IsNotBelieved()
    {
        var table = new ProcessTable(new ScriptedRunner(_ => new ProcessResult(1, "", "ps: out of processes\n")));

        await FluentActions.Awaiting(() => table.RunningAsync([7], Ct)).Should().ThrowAsync<ToolStopException>()
            .WithMessage("ps does not list this process: ps: out of processes");
    }
}
