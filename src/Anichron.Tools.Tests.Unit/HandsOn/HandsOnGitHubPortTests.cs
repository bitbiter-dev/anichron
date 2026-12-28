using Anichron.Tools.HandsOn;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class HandsOnGitHubPortTests
{
    private const string Merged = "https://github.com/mira/anichron/pull/21";
    private const string Unmerged = "https://github.com/mira/anichron/pull/22";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (HandsOnGitHubPort Port, ScriptedRunner Runner) Answers(string issue)
    {
        var runner = new ScriptedRunner(call => call.Arguments switch
        {
            ["issue", ..] => ScriptedRunner.Ok(issue),
            ["pr", "view", Merged, ..] => ScriptedRunner.Ok(/*lang=json,strict*/ """{"mergeCommit":{"oid":"abc"}}"""),
            ["pr", "view", Unmerged, ..] => ScriptedRunner.Ok(/*lang=json,strict*/ """{"mergeCommit":null}"""),
            _ => throw new InvalidOperationException($"unexpected call: {call.Line}"),
        });
        return (new HandsOnGitHubPort(new GhCli(runner, "/repo")), runner);
    }

    [Fact]
    public async Task AClosedIssue_HasTheMergeCommitsOfItsMergedPullRequests()
    {
        var (port, runner) = Answers($$"""{"title":"t","state":"CLOSED","stateReason":"COMPLETED","closedByPullRequestsReferences":[{"number":22,"url":"{{Unmerged}}"},{"number":21,"url":"{{Merged}}"}]}""");

        (await port.IssueAsync(7, Ct)).Should().BeEquivalentTo(new FindingIssue(7, "t", FindingIssueState.Closed, ["abc"]));

        runner.Calls.Select(call => call.Arguments).Should().BeEquivalentTo<IReadOnlyList<string>>(
            [
                ["issue", "view", "7", "--json", "title,state,stateReason,closedByPullRequestsReferences"],
                ["pr", "view", Unmerged, "--json", "mergeCommit"],
                ["pr", "view", Merged, "--json", "mergeCommit"],
            ],
            options => options.WithStrictOrdering());
    }

    [Theory]
    [InlineData("OPEN", "\"\"", (int)FindingIssueState.Open)]
    [InlineData("OPEN", "\"REOPENED\"", (int)FindingIssueState.Open)]
    [InlineData("CLOSED", "\"NOT_PLANNED\"", (int)FindingIssueState.NotPlanned)]
    [InlineData("CLOSED", "null", (int)FindingIssueState.Closed)]
    public async Task AnIssuesState_SaysHowItWasClosed(string state, string reason, int expected)
    {
        var (port, _) = Answers($$"""{"title":"t","state":"{{state}}","stateReason":{{reason}},"closedByPullRequestsReferences":[]}""");

        (await port.IssueAsync(7, Ct)).Should().BeEquivalentTo(new FindingIssue(7, "t", (FindingIssueState)expected, []));
    }
}
