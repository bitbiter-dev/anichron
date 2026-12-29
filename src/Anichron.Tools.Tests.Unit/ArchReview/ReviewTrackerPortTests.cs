using Anichron.Tools.ArchReview;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.ArchReview;

public sealed class ReviewTrackerPortTests
{
    private string answer = "";
    private string? input;
    private readonly ScriptedRunner runner;
    private readonly ReviewTrackerPort tracker;

    public ReviewTrackerPortTests()
    {
        runner = new ScriptedRunner(call =>
        {
            if (call.Arguments is [.., "--input", var file])
                input = File.ReadAllText(file);
            return new ProcessResult(0, answer, "");
        });
        tracker = new ReviewTrackerPort(new GhCli(runner, "/repo"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Called => runner.Calls.Should().ContainSingle().Which.Line;

    [Fact]
    public async Task Issue_IsReadWithItsMilestone()
    {
        answer = /*lang=json,strict*/ """{"id":7317078263,"number":5,"state":"open","labels":[{"name":"bug","color":"d73a4a"},{"name":"alpha"}],"milestone":{"number":12,"title":"Process","description":"x"}}""";

        (await tracker.IssueAsync(5, Ct)).Should().BeEquivalentTo(new ReviewIssue(7317078263, 5, "open", ["bug", "alpha"], new ReviewMilestone(12, "Process")));
        Called.Should().Be("gh api repos/{owner}/{repo}/issues/5");
    }

    [Fact]
    public async Task Issue_ClosedAndWithoutAMilestone_SaysSo()
    {
        answer = /*lang=json,strict*/ """{"id":1,"number":5,"state":"closed","labels":[],"milestone":null}""";

        var issue = await tracker.IssueAsync(5, Ct);

        issue.Milestone.Should().BeNull();
        issue.IsOpen.Should().BeFalse();
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"number":12,"description":"Order:\n"}""", "Order:\n")]
    [InlineData(/*lang=json,strict*/ """{"number":12,"description":null}""", "")]
    public async Task Description_IsTheMilestones(string json, string description)
    {
        answer = json;

        (await tracker.DescriptionAsync(12, Ct)).Should().Be(description);
        Called.Should().Be("gh api repos/{owner}/{repo}/milestones/12");
    }

    [Fact]
    public async Task Describe_SendsTheTextAsJson()
    {
        await tracker.DescribeAsync(12, "Order:\n\n- #5 \"x\"", Ct);

        Called.Should().StartWith("gh api --method PATCH repos/{owner}/{repo}/milestones/12 --silent --input ");
        JsonNode.Parse(input!)!["description"]!.GetValue<string>().Should().Be("Order:\n\n- #5 \"x\"");
    }

    [Fact]
    public async Task Blockers_AreReadAcrossPages()
    {
        answer = """[{"number":3,"state":"closed"},{"number":4}][{"number":5}]""";

        (await tracker.BlockersAsync(9, Ct)).Should().Equal(3, 4, 5);
        Called.Should().Be("gh api --paginate repos/{owner}/{repo}/issues/9/dependencies/blocked_by?per_page=100");
    }

    [Fact]
    public async Task Block_LinksTheBlockersDatabaseId()
    {
        await tracker.BlockAsync(9, new ReviewIssue(7317078263, 5, "open", [], null), Ct);

        Called.Should().Be("gh api --method POST repos/{owner}/{repo}/issues/9/dependencies/blocked_by --silent -F issue_id=7317078263");
    }

    [Fact]
    public async Task Close_LeavesTheComment()
    {
        await tracker.CloseAsync(9, "Reviewed.\n\nNothing filed.", Ct);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal("issue", "close", "9", "--comment", "Reviewed.\n\nNothing filed.");
    }
}
