using Anichron.Tools.HandsOn;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class TestbedCliTests
{
    private const string Script = "/repo/scripts/testbed.sh";

    private static (TestbedCli Testbed, ScriptedRunner Runner) With(ProcessResult result)
    {
        var runner = new ScriptedRunner(_ => result);
        return (new TestbedCli(runner, Script, "/repo"), runner);
    }

    [Theory]
    [InlineData("arities")]
    [InlineData("status")]
    [InlineData("pull")]
    public async Task AnObjectCommand_GivesItsObject(string command)
    {
        var (testbed, runner) = With(ScriptedRunner.Ok(/*lang=json,strict*/ """{"a":1}"""));

        var read = command switch
        {
            "arities" => await testbed.CommandsAsync(CancellationToken.None),
            "status" => await testbed.StatusAsync(CancellationToken.None),
            _ => await testbed.PullAsync(CancellationToken.None),
        };

        read!.ToJsonString().Should().Be(/*lang=json,strict*/ """{"a":1}""");
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call(Script, [command], "/repo", ""));
        testbed.Path.Should().Be(Script);
    }

    [Fact]
    public async Task Cases_GiveTheirIds()
    {
        var (testbed, runner) = With(ScriptedRunner.Ok(/*lang=json,strict*/ """["undated","scenario-move"]"""));

        (await testbed.CasesAsync(CancellationToken.None))!.ToJsonString().Should().Be(/*lang=json,strict*/ """["undated","scenario-move"]""");
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call(Script, ["cases"], "/repo", ""));
    }

    [Theory]
    [InlineData(1, "[]")]
    [InlineData(0, "{}")]
    public async Task FailedOrGarbledCases_AreNone(int exitCode, string output)
        => (await With(new ProcessResult(exitCode, output, "")).Testbed.CasesAsync(CancellationToken.None)).Should().BeNull();

    [Theory]
    [InlineData(1, /*lang=json,strict*/ """{"a":1}""")]
    [InlineData(0, "not json")]
    [InlineData(0, "[1]")]
    public async Task AFailedOrGarbledAnswer_IsNone(int exitCode, string output)
        => (await With(new ProcessResult(exitCode, output, "")).Testbed.StatusAsync(CancellationToken.None)).Should().BeNull();

    [Theory]
    [InlineData(0, true)]
    [InlineData(3, false)]
    public async Task ACommand_StreamsItsOutput_AndSaysWhetherItSucceeded(int exitCode, bool succeeded)
    {
        var (testbed, runner) = With(new ProcessResult(exitCode, "done\n", "warned\n"));
        await using var output = new StringWriter();

        (await testbed.RunAsync(["expire-session", "mira"], output, CancellationToken.None)).Should().Be(succeeded);

        output.ToString().Should().Be("done\nwarned\n");
        runner.Calls.Single().Arguments.Should().Equal("expire-session", "mira");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Logs_GiveBothOutputs_AndWhetherTheyWereRead(int exitCode, bool read)
    {
        var (testbed, runner) = With(new ProcessResult(exitCode, "api\n", "worker\n"));

        (await testbed.LogsAsync("2026-01-01T00:00:00Z", "2026-01-01T00:01:00Z", CancellationToken.None))
            .Should().Be((read, "api\nworker\n"));
        runner.Calls.Single().Arguments.Should().Equal("logs", "2026-01-01T00:00:00Z", "2026-01-01T00:01:00Z");
    }
}
