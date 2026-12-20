using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class LabelScriptsTests
{
    private const string Root = "/repo";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OpenIssue Issue(int number, string body, IReadOnlyList<string> labels, params string[] comments)
        => new(number, $"#{number}", body, "mira", labels, null, [], 0, 0, null, [], [.. comments.Select(comment => new IssueComment(comment, DateTimeOffset.UnixEpoch))]);

    [Fact]
    public async Task StateLabels_AreWhatTheirScriptLists()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok("needs-triage\nready-for-agent\n"));

        (await new LabelScripts(runner, Root).StateLabelsAsync(Ct)).Should().Equal("needs-triage", "ready-for-agent");

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call("/repo/scripts/state-labels.sh", [], Root, ""));
    }

    [Fact]
    public async Task AFailingStateLabelsScript_StopsTheReportWithItsError()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, "", "it broke\n"));

        var read = () => new LabelScripts(runner, Root).StateLabelsAsync(Ct);

        (await read.Should().ThrowAsync<ToolStopException>())
            .Which.Should().Match<ToolStopException>(e => e.Message == "/repo/scripts/state-labels.sh failed: it broke" && e.ExitCode == 1);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    public async Task Readiness_IsWhatItsScriptSaysOfTheIssue(int exitCode, bool passes)
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(exitCode, "", ""));

        (await new LabelScripts(runner, Root).PassesReadinessAsync(Issue(7, "## First caller", ["ready-for-agent", "alpha"], "## Decision"), Ct))
            .Should().Be(passes);

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call(
            "/repo/scripts/issue-readiness.sh",
            [],
            Root,
            /*lang=json,strict*/ """{"number":7,"body":"## First caller","labels":[{"name":"ready-for-agent"},{"name":"alpha"}],"comments":[{"body":"## Decision"}]}"""));
    }

    [Fact]
    public async Task Readiness_OfABareIssue_SendsEmptyLists()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok(""));

        await new LabelScripts(runner, Root).PassesReadinessAsync(Issue(10, "", []), Ct);

        runner.Calls.Single().StandardInput.Should().Be(/*lang=json,strict*/ """{"number":10,"body":"","labels":[],"comments":[]}""");
    }
}
