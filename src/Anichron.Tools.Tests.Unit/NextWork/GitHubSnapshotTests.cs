using Anichron.Testing.Time;
using Anichron.Tools.NextWork;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class GitHubSnapshotTests
{
    private readonly IIssueTracker gitHub = Substitute.For<IIssueTracker>();
    private readonly IWorktrees git = Substitute.For<IWorktrees>();
    private readonly ILabelScripts scripts = Substitute.For<ILabelScripts>();

    private static OpenIssue Issue(int number) => new(number, $"https://github.com/o/r/issues/{number}", $"#{number}", "", null, [], null, [], [], null, [], []);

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
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns([]);
        scripts.MissingPartsAsync(Arg.Is<IssueText>(issue => issue.Number == 8), Arg.Any<CancellationToken>()).Returns(["Design: missing"]);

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
    public async Task Readiness_IsAskedOfEachIssuesText()
    {
        OpenIssue issue = new(7, "https://github.com/o/r/issues/7", "#7", "## Design", "mira", ["bug", "ready-for-agent"], null, [], [], null, [], [new IssueComment("## Agent Brief", DateTimeOffset.UnixEpoch)]);
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns([issue]);
        gitHub.OpenMilestonesAsync(Arg.Any<CancellationToken>()).Returns([]);
        gitHub.AllOpenPullRequestsAsync(Arg.Any<CancellationToken>()).Returns([]);
        git.WorktreeBranchesAsync(Arg.Any<CancellationToken>()).Returns([]);
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns([]);
        IssueText? asked = null;
        scripts.MissingPartsAsync(Arg.Do<IssueText>(text => asked = text), Arg.Any<CancellationToken>()).Returns([]);

        await ReadAsync();

        asked.Should().BeEquivalentTo(new IssueText(7, "https://github.com/o/r/issues/7", "mira", "## Design", ["bug", "ready-for-agent"], ["## Agent Brief"]));
    }

    [Fact]
    public async Task AFailingRead_StopsTheSnapshot()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyList<string>>(_ => throw new GitHubException("api graphql", "it broke", unreachable: false));

        await FluentActions.Awaiting(ReadAsync).Should().ThrowAsync<GitHubException>();
    }

    [Fact]
    public async Task Issues_AreCheckedSideBySide_UpToTheLimit()
    {
        OpenIssue[] issues = [.. Enumerable.Range(1, GitHubSnapshot.ChecksAtOnce + 1).Select(Issue)];
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns(issues);
        await using var timeline = new Timeline();
        var check = new TaskCompletionSource<IReadOnlyList<string>>();
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns(check.Task);

        var read = ReadAsync();

        await scripts.ReceivedWithAnyArgs(GitHubSnapshot.ChecksAtOnce).MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>());
        timeline.Watch(read);
        check.SetResult([]);
        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));
        (await read).PassReadiness.Should().BeEquivalentTo(issues.Select(issue => issue.Number));
    }

    [Fact]
    public async Task TheReads_RunSideBySide()
    {
        var states = new TaskCompletionSource<IReadOnlyList<string>>();
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns(states.Task);
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns([]);

        var read = ReadAsync();

        await gitHub.ReceivedWithAnyArgs(1).OpenIssuesAsync(CancellationToken.None);
        await gitHub.ReceivedWithAnyArgs(1).OpenMilestonesAsync(CancellationToken.None);
        await gitHub.ReceivedWithAnyArgs(1).AllOpenPullRequestsAsync(CancellationToken.None);
        await git.ReceivedWithAnyArgs(1).WorktreeBranchesAsync(CancellationToken.None);
        states.SetResult(["needs-triage"]);
        (await read).StateLabels.Should().Equal("needs-triage");
    }

    [Fact]
    public async Task AFailingRead_AsksNoReadiness()
    {
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns([Issue(7)]);
        gitHub.OpenMilestonesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<OpenMilestone>>(new ToolStopException("it broke")));

        await FluentActions.Awaiting(ReadAsync).Should().ThrowAsync<ToolStopException>().WithMessage("it broke");

        await scripts.DidNotReceiveWithAnyArgs().MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFailingCheck_StopsTheWaitingOnes()
    {
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns([.. Enumerable.Range(1, GitHubSnapshot.ChecksAtOnce + 1).Select(Issue)]);
        var check = new TaskCompletionSource<IReadOnlyList<string>>();
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns(check.Task);

        await FluentActions.Awaiting(() =>
        {
            var read = ReadAsync();
            check.SetException(new ToolStopException("it broke"));
            return read;
        }).Should().ThrowAsync<ToolStopException>().WithMessage("it broke");
        await scripts.ReceivedWithAnyArgs(GitHubSnapshot.ChecksAtOnce).MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>());
    }
}
