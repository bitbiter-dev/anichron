using Anichron.Testing.Files;
using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.HeavyTurn;

/// <summary>The built tool, beside <c>scripts/with-lock.sh</c> where a test says so; every process is real.</summary>
public sealed class HeavyTurnToolTests : IAsyncLifetime
{
    /// <summary>Keeps the tools a script starts, which are the mutated build, out of Stryker's coverage (<c>docs/mutation-testing.md</c>).</summary>
    private const string outsideStryker = "unset STRYKER_COVERAGE_FILE STRYKER_COVERAGE_EPOCH_FILE STRYKER_MUTANT_FILE";

    private readonly ScratchDirectory scratch = new(Path.GetTempPath(), "heavy-turn-");
    private readonly BoundedRunner runner = new();
    private readonly StringWriter log = new() { NewLine = "\n" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Queue => HeavyLock.QueueIn(Path.Combine(scratch.Path, ".git"));

    public async ValueTask InitializeAsync() => (await runner.RunAsync("git", ["init", "-q", "-b", "feature"], scratch.Path, Ct)).ExitCode.Should().Be(0);

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        await log.DisposeAsync();
        scratch.Dispose();
    }

    private Task<int> InProcessAsync(CancellationToken ct, params string[] arguments)
        => ToolCommand.RunAsync(
            ["heavy-turn", .. arguments], new ToolSeams(runner, scratch.Path, TimeProvider.System, _ => null, log, log), () => Dispatched.SignalCode, ct);

    private Task<ProcessResult> ShAsync(string script)
        => runner.RunAsync("sh", ["-c", $"{outsideStryker}\n{script}", "sh", HeavyLockTests.Tools, RepositoryFile.Find("scripts/with-lock.sh")], scratch.Path, Ct);

    [Theory]
    [InlineData]
    [InlineData("short")]
    [InlineData("long", "true")]
    public async Task AnythingButAKindAndACommand_IsAUsageError(params string[] arguments)
    {
        (await InProcessAsync(Ct, arguments)).Should().Be(2);

        log.ToString().Should().Be("heavy-turn: usage: heavy-turn short|sweep <command> [<argument>...]\n");
        Directory.Exists(Queue).Should().BeFalse();
    }

    [Theory]
    [InlineData("short", 0)]
    [InlineData("sweep", 1)]
    public async Task ACommand_RunsInTheCallersDirectoryInItsTurn_AndGivesItsExitCode(string kind, int number)
    {
        var code = await InProcessAsync(Ct, kind, "sh", "-c", "cp \"$1\"/*.turn \"$1\"/*.command . && mv *.turn turn && mv *.command command; exit \"$2\"", "sh", Queue, "7");

        code.Should().Be(7);
        (await File.ReadAllTextAsync(Path.Combine(scratch.Path, "turn"), Ct)).Should().Contain($"\"Kind\":{number}").And.Contain("\"Labelled\":false");
        (await File.ReadAllTextAsync(Path.Combine(scratch.Path, "command"), Ct)).Should().StartWith("sh -c cp ").And.EndWith($" sh {Queue} 7\n");
        Directory.EnumerateFileSystemEntries(Queue).Should().BeEmpty();
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ASignal_EndsTheCommand_ThenLeavesTheQueue_WithTheSignalsCode()
    {
        var result = await ShAsync(
            """
            mkfifo started
            dotnet "$1" heavy-turn short sh -c 'echo $$ >started; exec sleep 1000' &
            tool=$!
            read -r command <started
            kill -TERM "$tool"
            wait "$tool"
            echo "exit $?"
            kill -0 "$command" 2>/dev/null && echo 'the command still runs'
            ls .git/anichron-locks/heavy.queue
            """);

        result.StandardOutput.Should().Be("exit 143\n");
    }

    [Fact]
    public async Task AKilledHolder_LosesItsSlotToTheNextRun()
    {
        var result = await ShAsync(
            """
            mkfifo started
            dotnet "$1" heavy-turn short sh -c 'echo $$ >started; exec sleep 1000' &
            tool=$!
            read -r command <started
            kill -KILL "$tool"
            wait "$tool" 2>/dev/null
            kill -KILL "$command"
            dotnet "$1" heavy-turn sweep echo ran 2>&1
            ls .git/anichron-locks/heavy.queue
            """);

        result.StandardOutput.Should().MatchRegex(@"^heavy-turn: skipped process \d+ in the heavy queue, which has exited\nran\n$");
    }

    [Fact]
    public async Task TheScript_CountsTheToolsTickets()
    {
        var result = await ShAsync(
            """
            mkfifo started release
            dotnet "$1" heavy-turn short sh -c 'echo up >started; read -r _ <release; echo tool ends' &
            tool=$!
            read -r _ <started
            mkfifo said
            WITH_LOCK_POLL_SECONDS=0 "$2" heavy echo script runs 2>said &
            script=$!
            exec 3<said
            read -r line <&3
            echo "$line"
            echo go >release
            wait "$tool"
            wait "$script"
            """);

        result.StandardOutput.Should().MatchRegex("^with-lock: waiting for the heavy lock, behind 1, held by process [0-9]+: sh -c echo up >started.*\ntool ends\nscript runs\n$");
    }

    [Fact]
    public async Task TheTool_CountsTheScriptsTickets()
    {
        var result = await ShAsync(
            """
            mkfifo started release said
            "$2" heavy sh -c 'echo up >started; read -r _ <release' &
            first=$!
            read -r _ <started
            ticket=$(ls .git/anichron-locks/heavy.queue | grep -v command)
            ln -s "$(readlink ".git/anichron-locks/heavy.queue/$ticket")" .git/anichron-locks/heavy.queue/0000000002
            dotnet "$1" heavy-turn short echo tool runs 2>said &
            tool=$!
            exec 3<said
            read -r line <&3
            echo "$line"
            kill -TERM "$tool"
            wait "$tool"
            echo "exit $?"
            echo go >release
            wait "$first"
            """);

        result.StandardOutput.Should().MatchRegex("^heavy-turn: waiting for the heavy lock, behind 2, held by process [0-9]+: sh -c echo up >started.*\nexit 143\n$");
    }

    [Fact]
    public async Task InACloneWithOneSlot_ASecondCommandWaitsForTheFirst()
    {
        var result = await ShAsync(
            """
            git config anichron.heavySlots 1
            mkfifo started release said
            dotnet "$1" heavy-turn short sh -c 'echo up >started; read -r _ <release' &
            first=$!
            read -r _ <started
            dotnet "$1" heavy-turn short echo second runs 2>said &
            second=$!
            exec 3<said
            read -r line <&3
            echo "$line"
            kill -TERM "$second"
            wait "$second"
            echo "exit $?"
            echo go >release
            wait "$first"
            """);

        result.StandardOutput.Should().MatchRegex("^heavy-turn: waiting for the heavy lock, behind 1, held by process [0-9]+: sh -c echo up >started.*\nexit 143\n$");
    }

    [Fact]
    public async Task ACommandWhoseCallerIsKilledBeforeItsTurn_NeverRuns()
    {
        var result = await ShAsync(
            """
            mkdir bin
            real=$(command -v git)
            cat >bin/git <<END
            #!/bin/sh
            if [ -s caller ]; then
              kill -KILL "\$(cat caller)" 2>/dev/null
              while [ "\$(ps -o ppid= -p "\$PPID" | tr -d ' ')" = "\$(cat caller)" ]; do :; done
            fi
            exec "$real" "\$@"
            END
            chmod +x bin/git
            mkfifo said
            PATH="$PWD/bin:$PATH" sh -c 'echo $$ >caller; dotnet "$1" heavy-turn sweep echo ran >said 2>&1; true' sh "$1" &
            cat said
            ls .git/anichron-locks/heavy.queue
            """);

        result.StandardOutput.Should().Be("heavy-turn: the process that started this run has gone, so it leaves the queue\n");
    }

    [Fact]
    public async Task ACloneWithABadNumberOfSlots_RunsNothing()
    {
        (await runner.RunAsync("git", ["config", "anichron.heavySlots", "0"], scratch.Path, Ct)).ExitCode.Should().Be(0);

        (await InProcessAsync(Ct, "short", "true")).Should().Be(1);

        log.ToString().Should().Be("heavy-turn: anichron.heavySlots in the git config is \"0\", not a whole number of at least 1\n");
        Directory.Exists(Queue).Should().BeFalse();
    }

    [Fact]
    public async Task AStepOfAnExpectingRun_NamesItsRun_SoItDoesNotWaitForIt()
    {
        (await runner.RunAsync("git", ["config", "anichron.heavySlots", "1"], scratch.Path, Ct)).ExitCode.Should().Be(0);
        var seams = new ToolSeams(runner, scratch.Path, TimeProvider.System, _ => null, log, log);
        var step = new ProcessResult(-1, "", "");

        var code = await HeavyLock.Expecting(seams)(
            async token =>
            {
                step = await new ProcessRunner().RunAsync(
                    "sh",
                    ["-c", $"{outsideStryker}\nexec dotnet \"$1\" heavy-turn sweep sh -c 'cat \"$1\"/*.turn' sh \"$2\"", "sh", HeavyLockTests.Tools, Queue],
                    scratch.Path,
                    token).WaitAsync(Timeline.DefaultSilenceLimit, token);
                return 4;
            },
            Ct);

        code.Should().Be(4);
        step.StandardOutput.Should().Contain($"\"StepOf\":{Environment.ProcessId},").And.Contain("\"Since\":\"20");
        Directory.EnumerateFileSystemEntries(Queue).Should().BeEmpty();
        (await runner.RunAsync("git", ["config", "branch.feature.anichronSince"], scratch.Path, Ct)).ExitCode.Should().Be(0);
    }
}
