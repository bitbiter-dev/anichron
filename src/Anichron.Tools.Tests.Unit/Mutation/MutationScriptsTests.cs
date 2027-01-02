using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationScriptsTests
{
    private const string Root = "/repo";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheTargets_AreTheProjectsTheirScriptListsForSrc()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok(
            "target App/App.csproj\nopted-out Lib/Lib.csproj\ntarget Other/Other.csproj\nweekly Tooling/Tooling.csproj\n"));

        var targets = await new MutationScripts(runner).TargetsAsync(Root, Ct);

        targets.EveryChange.Should().Equal("App/App.csproj", "Other/Other.csproj");
        targets.WeeklyOnly.Should().Equal("Tooling/Tooling.csproj");

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("/repo/scripts/mutation-targets.sh", ["/repo/src"], "/repo/src", ""));
    }

    [Fact]
    public async Task AFailingTargetsScript_StopsWithItsErrorAndExitTwo()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, "", "cannot evaluate\n"));

        var read = () => new MutationScripts(runner).TargetsAsync(Root, Ct);

        (await read.Should().ThrowAsync<ToolStopException>())
            .Which.Should().Match<ToolStopException>(e => e.Message == "cannot evaluate" && e.ExitCode == 2);
    }

    [Theory]
    [InlineData(0, null, "--solution", "Anichron.slnx")]
    [InlineData(1, null, "--solution", "Anichron.slnx")]
    [InlineData(0, "App", "--project", "App.Tests.Unit")]
    [InlineData(1, "App", "--project", "App.Tests.Unit")]
    public async Task TheUnitTests_RunUnderTheHeavyLockInSrcWithTheMutationOutput(int exitCode, string? project, string option, string value)
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(exitCode, "ran", ""));
        await using var output = new StringWriter();

        (await new MutationScripts(runner).UnitTestsAsync(Root, project, output, Ct)).Should().Be(exitCode);

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("dotnet", [HeavyLockTests.Tools, "heavy-turn", "short", $"mutation: dotnet test {option} {value}", "dotnet", "test", option, value], "/repo/src", ""));
        runner.Environments.Should().ContainSingle().Which.Should().Equal(new Dictionary<string, string> { ["ArtifactsPath"] = "/repo/src/.artifacts/mutation" });
        output.ToString().Should().Be("ran");
    }

    [Theory]
    [InlineData(0, false, "short")]
    [InlineData(2, true, "sweep")]
    public async Task ASweep_RunsUnderTheHeavyLockInSrcWithTheMutationOutputAndItsOwnTemporaryDirectoryAndReports(int exitCode, bool whole, string argument)
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(exitCode, "ran", ""));
        await using var output = new StringWriter();

        (await new MutationScripts(runner).SweepAsync(Root, whole ? TurnKind.Sweep : TurnKind.Short, ["--project", "App.csproj"], "/tmp/own", "/repo/reports", output, Ct)).Should().Be(exitCode);

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ScriptedRunner.Call("dotnet", [HeavyLockTests.Tools, "heavy-turn", argument, "mutation: stryker-sweep.sh --project App.csproj", "/repo/scripts/stryker-sweep.sh", "--project", "App.csproj", "--output", "/repo/reports"], "/repo/src", ""));
        runner.Environments.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new Dictionary<string, string> { ["TMPDIR"] = "/tmp/own", ["ArtifactsPath"] = "/repo/src/.artifacts/mutation" });
        output.ToString().Should().Be("ran");
    }
}
