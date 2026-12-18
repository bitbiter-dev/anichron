using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class UiScriptsTests
{
    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly UiPaths paths = new("/repo");
    private readonly UiScripts scripts;
    private string? fileName;
    private IReadOnlyList<string>? arguments;
    private string? directory;

    public UiScriptsTests() => scripts = new UiScripts(runner);

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync(
                Arg.Do<string>(name => fileName = name),
                Arg.Do<IReadOnlyList<string>>(args => arguments = args),
                Arg.Do<string>(where => directory = where),
                Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task TheScopeCheck_RunsTheUisNodeOnTheFilesAndReadsWhatItLeavesOut()
    {
        Answers("src/app/View.tsx\nsrc/a.test.ts\n");

        (await scripts.OutOfScopeAsync(paths, ["src/a.ts", "src/app/View.tsx", "src/a.test.ts"]))
            .Should().Equal("src/app/View.tsx", "src/a.test.ts");
        fileName.Should().Be("pnpm");
        arguments.Should().Equal("exec", "node", "/repo/scripts/ui-mutation-scope.mjs", "src/a.ts", "src/app/View.tsx", "src/a.test.ts");
        directory.Should().Be("/repo/src/Anichron.UI");
    }

    [Fact]
    public async Task TheScopeCheckOfNoFile_RunsNothing()
    {
        (await scripts.OutOfScopeAsync(paths, [])).Should().BeEmpty();

        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task AScopeCheckThatCannotRun_Refuses()
    {
        Answers("", 1, "Cannot find module '@stryker-mutator/core'\n");

        await FluentActions.Awaiting(() => scripts.OutOfScopeAsync(paths, ["src/a.ts"])).Should().ThrowAsync<UiMutationStopException>()
            .WithMessage("the scope check failed: Cannot find module '@stryker-mutator/core'");
    }

    [Fact]
    public async Task TheTally_RunsTheReportScript()
    {
        Answers(/*lang=json,strict*/ """{"detected":2,"total":3,"score":66.67}""");

        (await scripts.TallyAsync(paths, "/repo/out/report.json")).Should().Be(new Tally(2, 3, "66.67", null));
        fileName.Should().Be("/repo/scripts/mutation-report.sh");
        arguments.Should().Equal("tally", "/repo/out/report.json");
        directory.Should().Be("/repo");
    }

    [Fact]
    public async Task ATallyThatRefuses_SaysWhy()
    {
        Answers("", 1, "report.json has 1 pending mutant(s)\n");

        (await scripts.TallyAsync(paths, "report.json")).Should().Be(new Tally(0, 0, "", "report.json has 1 pending mutant(s)"));
    }
}
