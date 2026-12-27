using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class LabelScriptsTests
{
    private const string Root = "/repo";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IssueText Issue(int number, string body, IReadOnlyList<string> labels, params string[] comments)
        => new(number, $"https://github.com/o/r/issues/{number}", "mira", body, labels, comments);

    [Fact]
    public async Task StateLabels_AreWhatTheirScriptLists()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok("needs-triage\nready-for-agent\n"));

        (await new LabelScripts(runner, Root).StateLabelsAsync(Ct)).Should().Equal("needs-triage", "ready-for-agent");

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call("/repo/scripts/state-labels.sh", [], Root, ""));
    }

    [Fact]
    public async Task AFailingStateLabelsScript_StopsWithItsError()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, "", "it broke\n"));

        var read = () => new LabelScripts(runner, Root).StateLabelsAsync(Ct);

        (await read.Should().ThrowAsync<ToolStopException>())
            .Which.Should().Match<ToolStopException>(e => e.Message == "/repo/scripts/state-labels.sh failed: it broke" && e.ExitCode == 1);
    }

    [Fact]
    public async Task AnIssueTheScriptPasses_MissesNothing()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok(""));

        (await new LabelScripts(runner, Root).MissingPartsAsync(Issue(7, "## First caller", ["ready-for-agent", "alpha"], "## Decision"), Ct))
            .Should().BeEmpty();

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new ScriptedRunner.Call(
            "/repo/scripts/issue-readiness.sh",
            [],
            Root,
            /*lang=json,strict*/ """{"number":7,"url":"https://github.com/o/r/issues/7","author":{"login":"mira"},"body":"## First caller","labels":[{"name":"ready-for-agent"},{"name":"alpha"}],"comments":[{"body":"## Decision","authorAssociation":"OWNER"}]}"""));
    }

    [Fact]
    public async Task AnIssueTheScriptRefuses_MissesThePartsItPrints()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, "First caller: missing\n\nDesign: missing\n", "ignored"));

        (await new LabelScripts(runner, Root).MissingPartsAsync(Issue(7, "", []), Ct))
            .Should().Equal("First caller: missing", "Design: missing");
    }

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(2, "First caller: missing\n")]
    public async Task AReadinessScriptThatFails_StopsWithItsError(int exitCode, string printed)
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(exitCode, printed, "unreadable input\n"));

        var read = () => new LabelScripts(runner, Root).MissingPartsAsync(Issue(7, "", []), Ct);

        (await read.Should().ThrowAsync<ToolStopException>())
            .Which.Should().Match<ToolStopException>(e => e.Message == "/repo/scripts/issue-readiness.sh failed: unreadable input" && e.ExitCode == 1);
    }

    [Fact]
    public async Task Readiness_OfABareIssue_SendsEmptyLists()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok(""));

        await new LabelScripts(runner, Root).MissingPartsAsync(Issue(10, "", []), Ct);

        runner.Calls.Single().StandardInput.Should().Be(/*lang=json,strict*/ """{"number":10,"url":"https://github.com/o/r/issues/10","author":{"login":"mira"},"body":"","labels":[],"comments":[]}""");
    }
}
