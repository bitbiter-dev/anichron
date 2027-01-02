using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Verification;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary>A check with <c>"stack": true</c>, through <c>scripts/verify.sh e2e</c>.</summary>
public sealed class E2EStackTests : IAsyncLifetime
{
    private const string table = /*lang=json,strict*/ """
        {
          "checks": [{ "name": "e2e", "command": ["playwright"], "directory": "ui", "targets": "files", "stack": true, "slot": "heavy", "calls": [] }],
          "areas": []
        }
        """;

    private const string compose = "docker compose --project-name <stack> -f src/docker-compose.e2e.yml";
    private const string down = $"until it stops: {compose} down --volumes --remove-orphans --timeout 0";
    private const string untag = "until it stops: docker image rm --force anichron-api:<stack> anichron-worker:<stack>";
    private const string buildApi = "until it stops: docker build -f src/Anichron.API/Dockerfile -t anichron-api:<stack> src";
    private const string buildWorker = "until it stops: docker build -f src/Anichron.Worker/Dockerfile -t anichron-worker:<stack> src";
    private const string up = $"until it stops: {compose} up --detach --wait --quiet-pull";
    private const string port = $"{compose} port anichron-tls 8443";
    private const string others = "docker compose ls --all --format json";
    private const string logs = $"until it stops: {compose} logs --no-color";
    private const string judge = "until it stops: scripts/stack-errors.sh e2e -f src/docker-compose.e2e.yml";
    private const string tests = "playwright";

    private VerifyScene scene = null!;

    public async ValueTask InitializeAsync()
    {
        scene = await VerifyScene.CreateAsync(table);
        scene.Answers[others] = () => ScriptedRunner.Ok("[]\n");
        scene.Answers[port] = () => ScriptedRunner.Ok("127.0.0.1:32768\n");
        scene.Answers[logs] = () => ScriptedRunner.Ok("anichron-api-1 | no\n");
    }

    public ValueTask DisposeAsync() => scene.DisposeAsync();

    private string LogsFile => Path.Combine(scene.Checkout, "src/Anichron.UI/test-results/stack.log");

    private static string Under(string line) => $"[heavy,e2e] {(line.StartsWith(tests, StringComparison.Ordinal) ? "ui" : ".")}: {line}";

    private void ShouldHaveRun(params string[] lines) => scene.Ran.Should().Equal(lines.Select(Under));

    private static Func<ProcessResult> Fails(int exitCode, string output) => () => new ProcessResult(exitCode, output, "");

    [Fact]
    public async Task ARun_ClearsBuildsStartsTestsAndRemoves_InsideBothLocks()
    {
        scene.Write("e2e/hide.spec.ts");

        (await scene.VerifyAsync("e2e", "e2e/hide.spec.ts", "--", "--project", "firefox-phone")).Should().Be(0);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, "playwright ../e2e/hide.spec.ts --project firefox-phone", judge, down, untag);
        File.Exists(LogsFile).Should().BeFalse();
    }

    [Fact]
    public async Task ItsProcesses_AreGivenTheCheckoutsOwnNamesAndAPortDockerPicks()
    {
        await scene.VerifyAsync("e2e");

        var names = new Dictionary<string, string>
        {
            ["COMPOSE_PROJECT_NAME"] = scene.Stack,
            ["E2E_API_IMAGE"] = $"anichron-api:{scene.Stack}",
            ["E2E_WORKER_IMAGE"] = $"anichron-worker:{scene.Stack}",
            ["E2E_PORT"] = "0",
        };
        var ran = scene.Ran.Zip(scene.Environments).ToLookup(run => run.First, run => run.Second);
        ran[Under(up)].Should().ContainSingle().Which.Should().BeEquivalentTo(names);
        ran[Under(judge)].Should().ContainSingle().Which.Should().BeEquivalentTo(names);
        ran[Under(down)].Should().HaveCount(2).And.AllSatisfy(given => given.Should().BeEquivalentTo(names));
        ran[Under(tests)].Should().ContainSingle().Which.Should().BeEquivalentTo(new Dictionary<string, string>(names) { ["E2E_BASE_URL"] = "https://localhost:32768" });
    }

    [Fact]
    public async Task ASecondRunOfTheCheckout_WaitsWithoutAHeavySlot()
    {
        const int alwaysRuns = 1;
        var git = await scene.GitAsync("rev-parse", "--absolute-git-dir");
        await using var runner = new BoundedRunner();
        var running = await new ProcessTable(runner).RunningAsync([alwaysRuns], TestContext.Current.CancellationToken);
        Directory.CreateDirectory(LockDirectory.QueueIn(LockQueue.LocksIn(git), "e2e"));
        new LockDirectory(LockQueue.LocksIn(git), "e2e").Take(running[alwaysRuns]);
        scene.Answers["gh"] = scene.Interrupted;

        (await scene.VerifyAsync("e2e")).Should().Be(Dispatched.SignalCode);

        scene.Ran.Should().ContainSingle("it asks for its label while it waits, and does nothing else").Which.Should().StartWith("[e2e] .: gh ");
        scene.Log.ToString().Should().StartWith("verify: waiting for the e2e lock, behind 1, held by process 1");
    }

    [Theory]
    [InlineData("/Users/mira/anichron", "anichron-e2e-0a7c7706752e")]
    [InlineData("/Users/mira/anichron-2", "anichron-e2e-1b8c3c6c4a8c")]
    public void TheName_ComesFromTheCheckoutsPath(string checkout, string name)
        => E2EStack.NameOf(checkout).Should().Be(name);

    [Fact]
    public async Task ItSaysEachStep()
    {
        await scene.VerifyAsync("e2e");

        scene.Log.ToString().Replace(scene.Stack, "<stack>", StringComparison.Ordinal).Should().Be(
            """
            verify: clearing what an earlier run left of <stack>
            verify: building anichron-api:<stack>
            verify: building anichron-worker:<stack>
            verify: starting the stack <stack>
            verify: running on https://localhost:32768
            verify: looking for errors in the stack's logs
            verify: removing the stack <stack>

            """);
    }

    [Theory]
    [InlineData(buildApi, "building anichron-api:<stack>")]
    [InlineData(buildWorker, "building anichron-worker:<stack>")]
    public async Task AFailedBuild_IsPrinted_AndNoTestRunsOnOlderImages(string build, string step)
    {
        scene.Answers[build] = Fails(17, "CS0103 in A.cs\n");

        (await scene.VerifyAsync("e2e")).Should().Be(17);

        scene.Ran.Should().NotContain([Under(up), Under(tests), Under(logs)]);
        scene.Ran.TakeLast(3).Should().Equal(Under(build), Under(down), Under(untag));
        scene.Log.ToString().Replace(scene.Stack, "<stack>", StringComparison.Ordinal).Should().Contain($"verify: {step} failed, exit 17:\nverify: CS0103 in A.cs\n");
    }

    [Fact]
    public async Task AStackThatDoesNotStart_LeavesItsLogs()
    {
        scene.Answers[up] = Fails(1, "anichron-api is unhealthy\n");

        (await scene.VerifyAsync("e2e")).Should().Be(1);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, logs, down, untag);
        (await File.ReadAllTextAsync(LogsFile, TestContext.Current.CancellationToken)).Should().Be("anichron-api-1 | no\n");
        scene.Log.ToString().Should().Contain("anichron-api is unhealthy").And.Contain("verify: the stack's logs are in src/Anichron.UI/test-results/stack.log\n");
    }

    [Fact]
    public async Task AnAddressThatCannotBeRead_FailsTheRun()
    {
        scene.Answers[port] = () => new ProcessResult(1, "", "no such service\n");

        (await scene.VerifyAsync("e2e")).Should().Be(1);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, logs, down, untag);
        scene.Log.ToString().Should().Contain("verify: reading the stack's address failed, exit 1:\nverify: no such service\n");
    }

    [Fact]
    public async Task FailedTests_GiveTheirExitCode_AndLeaveTheStacksLogs()
    {
        scene.Answers[tests] = Fails(5, "");

        (await scene.VerifyAsync("e2e")).Should().Be(5);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, tests, judge, logs, down, untag);
        File.Exists(LogsFile).Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    public async Task AnErrorInTheStacksLogs_IsPrinted_FailsARunThatPassed_AndLeavesTheLogs(int tested, int exitCode)
    {
        scene.Answers[tests] = Fails(tested, "");
        scene.Answers[judge] = Fails(1, "anichron-worker: fail: Mira.Scheduler[0]\n");

        (await scene.VerifyAsync("e2e")).Should().Be(exitCode);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, tests, judge, logs, down, untag);
        File.Exists(LogsFile).Should().BeTrue();
        scene.Log.ToString().Should().Contain("verify: looking for errors in the stack's logs failed, exit 1:\nverify: anichron-worker: fail: Mira.Scheduler[0]\n");
    }

    [Theory]
    [InlineData(buildWorker)]
    [InlineData(up)]
    [InlineData(tests)]
    [InlineData(judge)]
    public async Task AStop_StillRemovesTheStack_InsideTheLocks(string at)
    {
        scene.Answers[at] = scene.Interrupted;

        (await scene.VerifyAsync("e2e")).Should().Be(Dispatched.SignalCode);

        scene.Ran.TakeLast(3).Should().Equal(Under(at), Under(down), Under(untag));
    }

    [Fact]
    public async Task ASignalThatCutsTheRemovalShort_StartsItAgain()
    {
        scene.Answers[tests] = () =>
        {
            scene.Answers[down] = scene.CutShort(() => scene.Answers.Remove(down));
            return ScriptedRunner.Ok("");
        };

        (await scene.VerifyAsync("e2e")).Should().Be(0);

        scene.Ran.TakeLast(5).Should().Equal(Under(judge), Under(down), Under(untag), Under(down), Under(untag));
        scene.Log.ToString().Should().Contain($"verify: removing the stack {scene.Stack} again\n");
    }

    [Fact]
    public async Task ASignalWhileClearing_EndsTheRunOnceTheLeftoverIsGone()
    {
        scene.Answers[down] = scene.CutShort(() => scene.Answers.Remove(down));

        (await scene.VerifyAsync("e2e")).Should().Be(Dispatched.SignalCode);

        ShouldHaveRun(down, untag, down, untag);
    }

    [Fact]
    public async Task LogsThatCannotBeRead_AreNotSaidToBeSaved()
    {
        scene.Answers[tests] = Fails(5, "");
        scene.Answers[logs] = Fails(1, "no such project\n");

        (await scene.VerifyAsync("e2e")).Should().Be(5);

        File.Exists(LogsFile).Should().BeFalse();
        scene.Log.ToString().Should().Contain("verify: reading the stack's logs failed, exit 1:\nverify: no such project\n").And.NotContain("logs are in");
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(5, 5)]
    public async Task ARemovalThatFails_IsSaid_AndFailsARunThatPassed(int tested, int exitCode)
    {
        scene.Answers[tests] = () =>
        {
            scene.Answers[down] = Fails(3, "network in use\n");
            return new ProcessResult(tested, "", "");
        };

        (await scene.VerifyAsync("e2e")).Should().Be(exitCode);

        scene.Ran[^1].Should().Be(Under(untag));
        scene.Log.ToString().Should().Contain($"verify: removing the stack {scene.Stack} failed, exit 3:\nverify: network in use\n");
    }

    [Fact]
    public async Task ImagesThatStay_FailARunThatPassed()
    {
        scene.Answers[tests] = () =>
        {
            scene.Answers[untag] = Fails(4, "image is in use\n");
            return ScriptedRunner.Ok("");
        };

        (await scene.VerifyAsync("e2e")).Should().Be(4);

        scene.Log.ToString().Should().Contain($"verify: removing anichron-api:{scene.Stack} and anichron-worker:{scene.Stack} failed, exit 4:\nverify: image is in use\n");
    }

    [Fact]
    public async Task ALeftoverThatCannotBeCleared_EndsTheRun()
    {
        scene.Answers[down] = Fails(1, "Cannot connect to the Docker daemon\n");

        (await scene.VerifyAsync("e2e")).Should().Be(1);

        ShouldHaveRun(down, untag);
        scene.Log.ToString().Should().Contain("Cannot connect to the Docker daemon");
    }

    [Fact]
    public async Task AStackWhoseCheckoutIsGone_IsRemovedByItsName()
    {
        const string file = "src/docker-compose.e2e.yml";
        scene.Write("a, b/README.md");
        var there = Path.Combine(scene.Checkout, "a, b");
        scene.Answers[others] = () => ScriptedRunner.Ok(
            $$"""
            [
              {"Name": "anichron-e2e-0a7c7706752e", "Status": "exited(1)", "ConfigFiles": "/Users/mira/anichron/{{file}}"},
              {"Name": "{{E2EStack.NameOf(there)}}", "Status": "running(4)", "ConfigFiles": "{{there}}/{{file}}"},
              {"Name": "anichron-e2e-mine", "Status": "running(1)", "ConfigFiles": "/Users/mira/anichron/{{file}}"},
              {"Name": "anichron-e2e-1b8c3c6c4a8c", "Status": "running(1)", "ConfigFiles": "/Users/mira/anichron/{{file}}"}
            ]
            """);

        (await scene.VerifyAsync("e2e")).Should().Be(0);

        scene.Ran.Skip(2).Take(4).Should().Equal(
            Under(others),
            Under("until it stops: docker compose --project-name anichron-e2e-0a7c7706752e down --volumes --remove-orphans --timeout 0"),
            Under("until it stops: docker image rm --force anichron-api:anichron-e2e-0a7c7706752e anichron-worker:anichron-e2e-0a7c7706752e"),
            Under(buildApi));
        scene.Log.ToString().Should().Contain("verify: removing anichron-e2e-0a7c7706752e, whose checkout is gone\n");
    }

    [Fact]
    public async Task ASignalWhileAnotherStackIsRemoved_EndsTheRunBeforeItBuilds()
    {
        const string stray = "anichron-e2e-0a7c7706752e";
        scene.Answers[others] = () => ScriptedRunner.Ok(
            $$"""[{"Name": "{{stray}}", "Status": "exited(1)", "ConfigFiles": "/Users/mira/anichron/src/docker-compose.e2e.yml"}]""");
        scene.Answers[$"until it stops: docker image rm --force anichron-api:{stray} anichron-worker:{stray}"] = scene.CutShort(() => { });

        (await scene.VerifyAsync("e2e")).Should().Be(Dispatched.SignalCode);

        scene.Ran[^1].Should().EndWith($"docker image rm --force anichron-api:{stray} anichron-worker:{stray}");
    }

    [Fact]
    public async Task OtherStacksThatCannotBeListed_FailNothing()
    {
        scene.Answers[others] = () => new ProcessResult(1, "", "unknown flag\n");

        (await scene.VerifyAsync("e2e")).Should().Be(0);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, tests, judge, down, untag);
        scene.Log.ToString().Should().Contain("verify: listing the stacks of other checkouts failed, exit 1:\nverify: unknown flag\n")
            .And.NotContain("cannot read the list");
    }

    [Theory]
    [InlineData("")]
    [InlineData("NAME STATUS\n")]
    [InlineData(/*lang=json,strict*/ """{"Name": "x"}""")]
    [InlineData(/*lang=json,strict*/ """[{"Name": "x"}]""")]
    [InlineData(/*lang=json,strict*/ """[{"Name": "x", "ConfigFiles": null}]""")]
    public async Task AListItCannotRead_FailsNothing(string listed)
    {
        scene.Answers[others] = () => ScriptedRunner.Ok(listed);

        (await scene.VerifyAsync("e2e")).Should().Be(0);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, tests, judge, down, untag);
        scene.Log.ToString().Should().Contain("verify: cannot read the list of other checkouts' stacks: ");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task AListThatNamesNoStack_RemovesNothing(string listed)
    {
        scene.Answers[others] = () => ScriptedRunner.Ok(listed);

        (await scene.VerifyAsync("e2e")).Should().Be(0);

        ShouldHaveRun(down, untag, others, buildApi, buildWorker, up, port, tests, judge, down, untag);
    }

    [Fact]
    public async Task WithoutATerminal_TheStackIsStillRemoved()
    {
        scene.Answers[tests] = () =>
        {
            scene.TerminalGone = true;
            return scene.Interrupted();
        };

        (await scene.VerifyAsync("e2e")).Should().Be(Dispatched.SignalCode);

        scene.Ran.TakeLast(3).Should().Equal(Under(tests), Under(down), Under(untag));
    }

    [Fact]
    public async Task WithoutDocker_TheRunEndsAndSaysSo()
    {
        scene.Answers[down] = VerifyScene.Missing;

        (await scene.VerifyAsync("e2e")).Should().Be(127);

        scene.Log.ToString().Should().Contain("verify: cannot start docker: ");
    }
}
