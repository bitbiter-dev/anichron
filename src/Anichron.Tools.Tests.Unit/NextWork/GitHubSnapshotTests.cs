using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using static Anichron.Tools.Tests.Unit.Processes.ScriptedRunner;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class GitHubSnapshotTests
{
    private const string Root = "/repo";

    private static readonly string[] SubIssueNumbers = ["91", "92"];

    private static readonly string[] Ones = ["x1", "x2"];

    private const string FirstPage = /*lang=json,strict*/ """
        {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":true,"endCursor":"c1"},"nodes":[
          {"number":7,"title":"Seven","body":"## First caller\n\nThe screen.","author":{"login":"mira"},
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"alpha"}]},
           "milestone":{"title":"Epic 6"},
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[{"login":"alice"}]},
           "issueDependenciesSummary":{"blockedBy":1,"blocking":2},
           "parent":{"number":3},
           "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[{"number":8,"state":"OPEN"},{"number":9,"state":"CLOSED"}]},
           "comments":{"pageInfo":{"hasNextPage":false},"nodes":[{"body":"## Decision","createdAt":"2026-01-02T03:04:05Z"}]}}
        ]}}}}
        """;

    private const string SecondPage = /*lang=json,strict*/ """
        {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":false,"endCursor":"c2"},"nodes":[
          {"number":8,"title":"Eight","body":"Wanted.","author":null,
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"}]},
           "milestone":null,
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "issueDependenciesSummary":{"blockedBy":0,"blocking":0},
           "parent":null,
           "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}},
          {"number":10,"title":"Ten","body":"","author":{"login":"mira"},
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "milestone":null,
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "issueDependenciesSummary":{"blockedBy":0,"blocking":0},
           "parent":null,
           "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}}
        ]}}}}
        """;

    private const string Milestones = """
        [{"number":6,"title":"Epic 6","description":"Order: #7 → #8"}]
        [{"number":7,"title":"Epic 7","description":null}]
        """;

    private const string PullRequests = /*lang=json,strict*/ """
        [{"number":401,"title":"feat: x (#7)","headRefName":"feat/7-x","closingIssuesReferences":[{"number":8}]}]
        """;

    private const string Worktrees = """
        worktree /repo
        HEAD 1
        branch refs/heads/master

        worktree /repo/.claude/worktrees/a
        HEAD 2
        branch refs/heads/feat/306-307-later

        worktree /repo/.claude/worktrees/b
        HEAD 3
        detached

        """;

    private static Func<Call, ProcessResult> Answers(Func<Call, ProcessResult?>? overrides = null) => call =>
        overrides?.Invoke(call) ?? call switch
        {
            { FileName: "/repo/scripts/state-labels.sh" } => Ok("needs-triage\nready-for-agent\n"),
            { FileName: "/repo/scripts/issue-readiness.sh" } => new(call.StandardInput.Contains("First caller", StringComparison.Ordinal) ? 0 : 1, "", ""),
            { FileName: "git", Arguments: ["worktree", "list", "--porcelain"] } => Ok(Worktrees),
            { FileName: "gh", Arguments: ["api", "graphql", "--paginate", .., var query] } when query.Contains("issues(states: OPEN", StringComparison.Ordinal)
                => Ok(FirstPage + "\n" + SecondPage),
            { FileName: "gh", Arguments: ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"] } => Ok(Milestones),
            { FileName: "gh", Arguments: ["pr", "list", ..] } => Ok(PullRequests),
            _ => throw new InvalidOperationException($"unexpected call: {call.Line}"),
        };

    private static async Task<(Snapshot Snapshot, ScriptedRunner Runner)> ReadAsync(Func<Call, ProcessResult?>? overrides = null)
    {
        var runner = new ScriptedRunner(Answers(overrides));
        return (await new GitHubSnapshot(runner, Root).ReadAsync(CancellationToken.None), runner);
    }

    [Fact]
    public async Task TheIssues_AreReadFromEveryPage()
    {
        var (snapshot, _) = await ReadAsync();

        snapshot.Issues.Should().BeEquivalentTo(
            [
                new OpenIssue(
                    7, "Seven", "## First caller\n\nThe screen.", "mira", ["ready-for-agent", "alpha"], "Epic 6", ["alice"], 1, 2, 3, [8],
                    [new IssueComment("## Decision", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero))]),
                new OpenIssue(8, "Eight", "Wanted.", null, ["ready-for-agent"], null, [], 0, 0, null, [], []),
                new OpenIssue(10, "Ten", "", "mira", [], null, [], 0, 0, null, [], []),
            ],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task TheIssueQuery_ReadsEveryConnectionFiftyAtATime()
    {
        var (_, runner) = await ReadAsync();

        var call = runner.Calls.Single(c => c.Arguments.Count > 1 && c.Arguments[1] == "graphql");
        call.Arguments.Should().HaveCount(9).And.StartWith(
            ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-f"]);
        call.Arguments[^1].Should().StartWith("query=").And.Contain("issues(states: OPEN, first: 50, after: $endCursor)")
            .And.Contain("labels(first: 100) { pageInfo { hasNextPage } nodes { name } }")
            .And.Contain("comments(first: 100) { pageInfo { hasNextPage } nodes { body createdAt } }");
        call.WorkingDirectory.Should().Be(Root);
    }

    [Theory]
    [InlineData("labels", "name", /*lang=json,strict*/ """{"name":"x1"}""", /*lang=json,strict*/ """{"name":"x2"}""")]
    [InlineData("assignees", "login", /*lang=json,strict*/ """{"login":"x1"}""", /*lang=json,strict*/ """{"login":"x2"}""")]
    [InlineData("subIssues", "number state", /*lang=json,strict*/ """{"number":91,"state":"OPEN"}""", /*lang=json,strict*/ """{"number":92,"state":"OPEN"}""")]
    [InlineData("comments", "body createdAt", /*lang=json,strict*/ """{"body":"x1","createdAt":"2026-01-01T00:00:00Z"}""", /*lang=json,strict*/ """{"body":"x2","createdAt":"2026-01-02T00:00:00Z"}""")]
    public async Task AConnectionPastOnePage_IsReadInFull(string connection, string fields, string first, string second)
    {
        var page = FirstPage.Replace(
            $"\"{connection}\":{{\"pageInfo\":{{\"hasNextPage\":false}}", $"\"{connection}\":{{\"pageInfo\":{{\"hasNextPage\":true}}", StringComparison.Ordinal);
        string? query = null;
        var (snapshot, _) = await ReadAsync(call => call switch
        {
            { FileName: "gh", Arguments: ["api", "graphql", "--paginate", "-F", "owner={owner}", "-F", "repo={repo}", "-F", "number=7", "-f", var q] } => Full(q),
            { FileName: "gh", Arguments: [.., var q] } when q.Contains("issues(states: OPEN", StringComparison.Ordinal) => Ok(page),
            _ => null,
        });

        query.Should().Be(
            "query=query($owner: String!, $repo: String!, $number: Int!, $endCursor: String) { repository(owner: $owner, name: $repo) { issue(number: $number) { "
            + $"{connection}(first: 100, after: $endCursor) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }} }} }}");
        var issue = snapshot.Issues[0];
        (connection switch
        {
            "labels" => issue.Labels,
            "assignees" => issue.Assignees,
            "subIssues" => issue.OpenChildren.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
            _ => issue.Comments.Select(c => c.Body).ToList(),
        }).Should().Equal(connection == "subIssues" ? SubIssueNumbers : Ones);

        ProcessResult Full(string q)
        {
            query = q;
            return Ok(Connection(first) + Connection(second));
        }

        string Connection(string node)
            => "{\"data\":{\"repository\":{\"issue\":{\"" + connection + "\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[" + node + "]}}}}}\n";
    }

    [Fact]
    public async Task Milestones_AreReadFromEveryPage()
    {
        var (snapshot, _) = await ReadAsync();

        snapshot.Milestones.Should().Equal(new OpenMilestone("Epic 6", "Order: #7 → #8"), new OpenMilestone("Epic 7", null));
    }

    [Fact]
    public async Task OpenPullRequests_AreRead()
    {
        var (snapshot, runner) = await ReadAsync();

        snapshot.PullRequests.Should().BeEquivalentTo([new PullRequestRef(401, "feat: x (#7)", "feat/7-x", [8])]);
        runner.Calls.Single(c => c.Arguments is ["pr", ..]).Arguments.Should().Equal(
            "pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,closingIssuesReferences");
    }

    [Fact]
    public async Task WorktreeBranches_AreRead_ADetachedOneLeftOut()
    {
        var (snapshot, runner) = await ReadAsync();

        snapshot.WorktreeBranches.Should().Equal("master", "feat/306-307-later");
        runner.Calls.Single(c => c.FileName == "git").WorkingDirectory.Should().Be(Root);
    }

    [Fact]
    public async Task StateLabels_ComeFromTheirScript()
    {
        var (snapshot, _) = await ReadAsync();

        snapshot.StateLabels.Should().Equal("needs-triage", "ready-for-agent");
    }

    [Fact]
    public async Task Readiness_IsAskedOfItsScript_ForEveryIssue()
    {
        var (snapshot, runner) = await ReadAsync();

        snapshot.PassReadiness.Should().BeEquivalentTo([7]);
        runner.Calls.Where(c => c.FileName.EndsWith("issue-readiness.sh", StringComparison.Ordinal)).Select(c => c.StandardInput)
            .Should().Equal(
                /*lang=json,strict*/ """{"number":7,"body":"## First caller\n\nThe screen.","labels":[{"name":"ready-for-agent"},{"name":"alpha"}],"comments":[{"body":"## Decision"}]}""",
                /*lang=json,strict*/ """{"number":8,"body":"Wanted.","labels":[{"name":"ready-for-agent"}],"comments":[]}""",
                /*lang=json,strict*/ """{"number":10,"body":"","labels":[],"comments":[]}""");
    }

    [Theory]
    [InlineData("/repo/scripts/state-labels.sh")]
    [InlineData("git")]
    [InlineData("gh")]
    public async Task AFailingCall_StopsTheReportWithItsError(string fileName)
    {
        var read = () => ReadAsync(call => call.FileName == fileName ? new ProcessResult(1, "", "it broke\n") : null);

        (await read.Should().ThrowAsync<ToolStopException>())
            .Which.Should().Match<ToolStopException>(e => e.Message == $"{fileName} failed: it broke" && e.ExitCode == 1);
    }

    [Fact]
    public async Task AReadinessScriptThatCannotReadItsInput_FailsTheIssue()
    {
        var (snapshot, _) = await ReadAsync(call => call.FileName.EndsWith("issue-readiness.sh", StringComparison.Ordinal) ? new ProcessResult(2, "", "") : null);

        snapshot.PassReadiness.Should().BeEmpty();
    }
}
