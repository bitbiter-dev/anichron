using Anichron.Testing.Files;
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

    /// <summary>Holds both slots, starts a third command, and frees the slots once it says that it waits.</summary>
    private const string waitForASlot = """
        mkdir -p "$1"
        me="$$@$(ps -o lstart= -p $$ | tr -s ' ' _)"
        ln -s "$me" "$1/0000000001"
        ln -s "$me" "$1/0000000002"
        WITH_LOCK_POLL_SECONDS=0.1 "$2" heavy true 2>said &
        until [ -s said ] || ! kill -0 $! 2>/dev/null; do sleep 0.05; done
        rm "$1"/000000000[12]
        wait $!
        cat said
        """;

    [Fact]
    public async Task TheScript_QueuesWhereTheQueueIs_AndSaysWhenAWaitStartsAndEnds()
    {
        using var checkout = new ScratchDirectory(Path.GetTempPath(), "heavy-lock-");
        var processes = new BoundedRunner();
        (await processes.RunAsync("git", ["init", "-q"], checkout.Path, Ct)).ExitCode.Should().Be(0);

        var result = await processes.RunAsync(
            "bash",
            ["-c", waitForASlot, "bash", HeavyLock.QueueIn(Path.Combine(checkout.Path, ".git")), RepositoryFile.Find("scripts/with-lock.sh")],
            checkout.Path,
            Ct);

        result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().SatisfyRespectively(
            waits => waits.Should().StartWith(HeavyLock.Waits),
            taken => taken.Should().Be(HeavyLock.Taken));
    }
}
