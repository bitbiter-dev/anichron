using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class HeavyLockTests
{
    private static readonly Dictionary<string, string> environment = new() { ["TMPDIR"] = "/tmp/own" };

    private readonly ScriptedRunner runner = new(_ => new ProcessResult(3, "tested\n", ""));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<int> RunAsync(TextWriter? output)
        => HeavyLock.RunAsync(runner, "/repo", ["dotnet", "test"], "/repo/src", environment, output, Ct);

    private void RanUnderTheLock()
    {
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("/repo/scripts/with-lock.sh", ["heavy", "dotnet", "test"], "/repo/src", ""));
        runner.Environments.Should().ContainSingle().Which.Should().BeSameAs(environment);
    }

    [Fact]
    public async Task ACommand_RunsUnderTheLockOnThisProcesssOutput()
    {
        (await RunAsync(null)).Should().Be(3);

        RanUnderTheLock();
        runner.Attached.Should().Be(1);
    }

    [Fact]
    public async Task ACommandWithAnOutput_IsStreamedThere()
    {
        await using var output = new StringWriter();

        (await RunAsync(output)).Should().Be(3);

        RanUnderTheLock();
        runner.Attached.Should().Be(0);
        output.ToString().Should().Be("tested\n");
    }

    [Fact]
    public void TheQueue_IsWhereTheScriptKeepsIt()
        => HeavyLock.QueueIn("/repo/.git").Should().Be("/repo/.git/anichron-locks/heavy.queue");
}
