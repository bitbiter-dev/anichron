using Anichron.Tools.MutationRuns;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.MutationRuns;

public sealed class MutationRunsToolTests : IDisposable
{
    private readonly ScratchDirectory common = new(Path.GetTempPath(), "mutation-runs-");
    private readonly StringWriter output = new();
    private readonly ScriptedRunner runner;

    public MutationRunsToolTests() => runner = new ScriptedRunner(_ => ScriptedRunner.Ok($"{common.Path}\n"));

    public void Dispose()
    {
        common.Dispose();
        output.Dispose();
    }

    private Task<int> RunAsync(params string[] arguments)
        => MutationRunsTool.RunAsync(
            arguments, new ToolSeams(runner, "/repo", TimeProvider.System, _ => null, output, TextWriter.Null), TestContext.Current.CancellationToken);

    [Fact]
    public async Task TheReport_IsOfTheRunsUnderTheCommonGitDirectory_AndNamesTheirFolder()
    {
        new RunStore(common.Path).Save(new MutationRun(MutationRun.Ui, new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero), null, "c0ffee", null, 60, 0, []));

        (await RunAsync()).Should().Be(0);

        output.ToString().ReplaceLineEndings("\n").Should().Be(
            $"runs: 1, 2030-01-02 to 2030-01-02, 1m 00s; stopped: 0\n\nThe records, a JSON file for each run: {common.Path}/anichron-mutation-runs\n");
    }

    [Fact]
    public async Task AnArgument_IsAUsageError()
    {
        var run = () => RunAsync("--all");

        (await run.Should().ThrowAsync<ToolStopException>().WithMessage("usage: scripts/mutation-runs.sh")).Which.ExitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
    }
}
