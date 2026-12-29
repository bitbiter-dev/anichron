using Anichron.Tools.Tests.Unit.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.LightTurn;

/// <summary>The built tool, alone and under <c>verify</c>; every process is real. What it shares with <c>heavy-turn</c> is tested there.</summary>
public sealed class LightTurnToolTests : IAsyncLifetime
{
    /// <summary>Keeps the tools a script starts, which are the mutated build, out of Stryker's coverage (<c>docs/mutation-testing.md</c>).</summary>
    private const string outsideStryker = "unset STRYKER_COVERAGE_FILE STRYKER_COVERAGE_EPOCH_FILE STRYKER_MUTANT_FILE";

    private readonly ScratchDirectory scratch = new(Path.GetTempPath(), "light-turn-");
    private readonly BoundedRunner runner = new();
    private readonly StringWriter log = new() { NewLine = "\n" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Queue => Path.Combine(scratch.Path, ".git", "anichron-locks", "light.queue");

    public async ValueTask InitializeAsync() => (await runner.RunAsync("git", ["init", "-q", "-b", "feature"], scratch.Path, Ct)).ExitCode.Should().Be(0);

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        await log.DisposeAsync();
        scratch.Dispose();
    }

    private Task<int> InProcessAsync(params string[] arguments)
        => ToolCommand.RunAsync(
            ["light-turn", .. arguments], new ToolSeams(runner, scratch.Path, TimeProvider.System, _ => null, log, log), () => Dispatched.SignalCode, Ct);

    [Theory]
    [InlineData]
    [InlineData("verify lint")]
    public async Task AnythingButATextAndACommand_IsAUsageError(params string[] arguments)
    {
        (await InProcessAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be("light-turn: usage: light-turn <text> <command> [<argument>...]\n");
        Directory.Exists(Queue).Should().BeFalse();
    }

    [Fact]
    public async Task ACommand_RunsInItsTurn_AndOthersReadItAsTheText()
    {
        var code = await InProcessAsync("verify lint", "sh", "-c", "cat \"$1\"/*.command >command; exit 7", "sh", Queue);

        code.Should().Be(7);
        (await File.ReadAllTextAsync(Path.Combine(scratch.Path, "command"), Ct)).Should().Be("verify lint\n");
        Directory.EnumerateFileSystemEntries(Queue).Should().BeEmpty();
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ACommandThatIsNotInstalled_IsSaidAsItsOwnOutput_AndTheQueueIsEmptyAfterwards()
    {
        var result = await runner.RunAsync(
            "sh", ["-c", $"{outsideStryker}; exec dotnet \"$@\"", "sh", HeavyLockTests.Tools, "light-turn", "verify lint", "no-such-linter", "--fix"], scratch.Path, Ct);

        result.ExitCode.Should().Be(127);
        (result.StandardOutput + result.StandardError).Should().StartWith("cannot start no-such-linter: ");
        Directory.EnumerateFileSystemEntries(Queue).Should().BeEmpty();
    }

    [Fact]
    public async Task ASignalToAWholeRun_EndsTheCheckThatRunsAndTheOneThatWaits_AndLeavesTheQueueEmpty()
    {
        await File.WriteAllTextAsync(
            Path.Combine(scratch.Path, "table"),
            /*lang=json,strict*/ """
            {
              "checks": [
                { "name": "one", "command": ["sh", "-c", "echo $$ >>ran; echo up >started; exec sleep 1000"], "slot": "light", "calls": [] },
                { "name": "two", "command": ["sh", "-c", "echo $$ >>ran; echo up >started; exec sleep 1000"], "slot": "light", "calls": [] }
              ],
              "areas": [{ "name": "all", "paths": [""], "checks": ["one", "two"] }]
            }
            """,
            Ct);

        var result = await runner.RunAsync(
            "sh",
            [
                "-c",
                $"""
                {outsideStryker}
                mkdir -p scripts src/Anichron.Tests.Integration
                mv table scripts/verification.json
                git add -A
                git -c user.name=mira -c user.email=mira@example.org -c commit.gpgsign=false commit -q -m table
                git update-ref refs/remotes/origin/master HEAD
                mkfifo started said
                echo change >changed
                dotnet "$1" verify "$PWD" >output 2>said &
                run=$!
                exec 3<said
                read -r _ <started
                read -r line <&3
                echo "$line"
                kill -TERM "$run"
                wait "$run"
                echo "exit $?"
                wc -l <ran | tr -d ' '
                kill -0 "$(cat ran)" 2>/dev/null && echo 'the command still runs'
                ls .git/anichron-locks/light.queue
                """,
                "sh",
                HeavyLockTests.Tools,
            ],
            scratch.Path,
            Ct);

        result.StandardOutput.Should().MatchRegex("^verify: (one|two): waiting for the light lock, behind 1, held by process [0-9]+: verify (one|two)\nexit 143\n1\n$");
        var record = JsonNode.Parse(await File.ReadAllTextAsync(Directory.EnumerateFiles(Path.Combine(scratch.Path, ".git", "anichron-verification-runs")).Single(), Ct))!;
        record["checks"]!.AsArray().Should().HaveCount(2).And.OnlyContain(check => check["exitCode"] == null);
    }
}
