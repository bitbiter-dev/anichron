using Anichron.Tools.NextWork;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class GitHubSnapshotTests
{
    private readonly IIssueTracker gitHub = Substitute.For<IIssueTracker>();
    private readonly IWorktrees git = Substitute.For<IWorktrees>();
    private readonly ILabelScripts scripts = Substitute.For<ILabelScripts>();

    private static OpenIssue Issue(int number) => new(number, $"#{number}", "", null, [], null, [], 0, 0, null, [], []);

    private Task<Snapshot> ReadAsync() => new GitHubSnapshot(gitHub, git, scripts).ReadAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task TheSnapshot_HoldsWhatGitHubTheWorktreesAndTheScriptsSay()
    {
        OpenIssue[] issues = [Issue(7), Issue(8), Issue(10)];
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns(issues);
        gitHub.OpenMilestonesAsync(Arg.Any<CancellationToken>()).Returns([new OpenMilestone("Epic 6", "Order: #7")]);
        gitHub.AllOpenPullRequestsAsync(Arg.Any<CancellationToken>()).Returns([new PullRequestRef(401, "feat: x (#7)", "feat/7-x", [8])]);
        git.WorktreeBranchesAsync(Arg.Any<CancellationToken>()).Returns(["master", "feat/7-x"]);
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns(["needs-triage", "ready-for-agent"]);
        scripts.PassesReadinessAsync(Arg.Is<OpenIssue>(issue => issue.Number != 8), Arg.Any<CancellationToken>()).Returns(true);

        var snapshot = await ReadAsync();

        snapshot.Should().BeEquivalentTo(new Snapshot(
            issues,
            [new OpenMilestone("Epic 6", "Order: #7")],
            [new PullRequestRef(401, "feat: x (#7)", "feat/7-x", [8])],
            ["master", "feat/7-x"],
            ["needs-triage", "ready-for-agent"],
            new HashSet<int> { 7, 10 }));
    }

    [Fact]
    public async Task AFailingRead_StopsTheSnapshot()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyList<string>>(_ => throw new GitHubException("api graphql", "it broke", unreachable: false));

        await FluentActions.Awaiting(ReadAsync).Should().ThrowAsync<GitHubException>();
        await gitHub.DidNotReceiveWithAnyArgs().OpenIssuesAsync(CancellationToken.None);
    }
}
