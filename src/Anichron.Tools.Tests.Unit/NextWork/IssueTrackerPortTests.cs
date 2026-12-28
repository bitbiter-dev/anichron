using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using static Anichron.Tools.Tests.Unit.Processes.ScriptedRunner;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class IssueTrackerPortTests
{
    private const string Root = "/repo";

    private static readonly string[] LinkedNumbers = ["91", "92"];

    private static readonly string[] Ones = ["x1", "x2"];

    private const string FirstPage = /*lang=json,strict*/ """
        {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":true,"endCursor":"c1"},"nodes":[
          {"number":7,"url":"https://github.com/o/r/issues/7","title":"Seven","body":"## First caller\n\nThe screen.","author":{"__typename":"User","login":"mira"},
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"alpha"}]},
           "milestone":{"title":"Epic 6"},
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[{"login":"alice"}]},
           "blockedBy":{"pageInfo":{"hasNextPage":false},"nodes":[{"number":5,"state":"CLOSED"},{"number":6,"state":"OPEN"}]},
           "parent":{"number":3},
           "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[{"number":8,"state":"OPEN"},{"number":9,"state":"CLOSED"}]},
           "comments":{"pageInfo":{"hasNextPage":false},"nodes":[
            {"body":"## Objection","createdAt":"2026-01-01T03:04:05Z","authorAssociation":"NONE"},
            {"body":"## Decision","createdAt":"2026-01-02T03:04:05Z","authorAssociation":"OWNER"},
            {"body":"## Open questions","createdAt":"2026-01-03T03:04:05Z","authorAssociation":"COLLABORATOR"}]}}
        ]}}}}
        """;

    private const string SecondPage = /*lang=json,strict*/ """
        {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":false,"endCursor":"c2"},"nodes":[
          {"number":8,"url":"https://github.com/o/r/issues/8","title":"Eight","body":"Wanted.","author":null,
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"}]},
           "milestone":null,
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "blockedBy":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "parent":null,
           "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}},
          {"number":10,"url":"https://github.com/o/r/issues/10","title":"Ten","body":"","author":{"__typename":"Bot","login":"github-actions"},
           "labels":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "milestone":null,
           "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
           "blockedBy":{"pageInfo":{"hasNextPage":false},"nodes":[]},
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
        [{"number":401,"title":"feat: x (#7)","headRefName":"feat/7-x","isCrossRepository":false,"closingIssuesReferences":[{"number":8}]},
         {"number":402,"title":"feat: y (#10)","headRefName":"feat/10-y","isCrossRepository":true,"closingIssuesReferences":[{"number":10}]}]
        """;

    private static Func<Call, ProcessResult> Answers(Func<Call, ProcessResult?>? overrides = null) => call =>
        overrides?.Invoke(call) ?? call switch
        {
            { FileName: "gh", Arguments: ["api", "graphql", "--paginate", .., var query] } when query.Contains("issues(states: OPEN", StringComparison.Ordinal)
                => Ok(FirstPage + "\n" + SecondPage),
            { FileName: "gh", Arguments: ["api", "--paginate", "repos/{owner}/{repo}/milestones?state=open&per_page=100"] } => Ok(Milestones),
            { FileName: "gh", Arguments: ["pr", "list", ..] } => Ok(PullRequests),
            _ => throw new InvalidOperationException($"unexpected call: {call.Line}"),
        };

    private static async Task<(Read Snapshot, ScriptedRunner Runner)> ReadAsync(Func<Call, ProcessResult?>? overrides = null)
    {
        var runner = new ScriptedRunner(Answers(overrides));
        var gh = new IssueTrackerPort(new GhCli(runner, Root));
        var ct = TestContext.Current.CancellationToken;
        return (new Read(await gh.OpenIssuesAsync(ct), await gh.OpenMilestonesAsync(ct), await gh.AllOpenPullRequestsAsync(ct)), runner);
    }

    private sealed record Read(IReadOnlyList<OpenIssue> Issues, IReadOnlyList<OpenMilestone> OpenMilestones, IReadOnlyList<PullRequestRef> OpenPullRequests);

    [Fact]
    public async Task TheIssues_AreReadFromEveryPage_WithTheOwnersCommentsAlone()
    {
        var (snapshot, _) = await ReadAsync();

        snapshot.Issues.Should().BeEquivalentTo(
            [
                new OpenIssue(
                    7, "https://github.com/o/r/issues/7", "Seven", "## First caller\n\nThe screen.", "mira", ["ready-for-agent", "alpha"], "Epic 6", ["alice"], [6], 3, [8],
                    [new IssueComment("## Decision", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero))]),
                new OpenIssue(8, "https://github.com/o/r/issues/8", "Eight", "Wanted.", null, ["ready-for-agent"], null, [], [], null, [], []),
                new OpenIssue(10, "https://github.com/o/r/issues/10", "Ten", "", "app/github-actions", [], null, [], [], null, [], []),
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
            .And.Contain("nodes { number url title body author { __typename login } ")
            .And.Contain("labels(first: 100) { pageInfo { hasNextPage } nodes { name } }")
            .And.Contain("comments(first: 100) { pageInfo { hasNextPage } nodes { body createdAt authorAssociation } }");
        call.WorkingDirectory.Should().Be(Root);
    }

    [Theory]
    [InlineData("labels", "name", /*lang=json,strict*/ """{"name":"x1"}""", /*lang=json,strict*/ """{"name":"x2"}""")]
    [InlineData("assignees", "login", /*lang=json,strict*/ """{"login":"x1"}""", /*lang=json,strict*/ """{"login":"x2"}""")]
    [InlineData("blockedBy", "number state", /*lang=json,strict*/ """{"number":91,"state":"OPEN"}""", /*lang=json,strict*/ """{"number":92,"state":"OPEN"}""")]
    [InlineData("subIssues", "number state", /*lang=json,strict*/ """{"number":91,"state":"OPEN"}""", /*lang=json,strict*/ """{"number":92,"state":"OPEN"}""")]
    [InlineData(
        "comments",
        "body createdAt authorAssociation",
        /*lang=json,strict*/ """{"body":"x1","createdAt":"2026-01-01T00:00:00Z","authorAssociation":"OWNER"}""",
        /*lang=json,strict*/ """{"body":"x2","createdAt":"2026-01-02T00:00:00Z","authorAssociation":"OWNER"}""")]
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
            "blockedBy" => Text(issue.BlockedBy),
            "subIssues" => Text(issue.OpenChildren),
            _ => issue.Comments.Select(c => c.Body).ToList(),
        }).Should().Equal(connection is "blockedBy" or "subIssues" ? LinkedNumbers : Ones);

        static List<string> Text(IReadOnlyList<int> numbers) => [.. numbers.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))];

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

        snapshot.OpenMilestones.Should().Equal(new OpenMilestone("Epic 6", "Order: #7 → #8"), new OpenMilestone("Epic 7", null));
    }

    [Fact]
    public async Task OpenPullRequests_AreRead_AndNoForks()
    {
        var (snapshot, runner) = await ReadAsync();

        snapshot.OpenPullRequests.Should().BeEquivalentTo([new PullRequestRef(401, "feat: x (#7)", "feat/7-x", [8])]);
        runner.Calls.Single(c => c.Arguments is ["pr", ..]).Arguments.Should().Equal(
            "pr", "list", "--state", "open", "--limit", "1000", "--json", "number,title,headRefName,isCrossRepository,closingIssuesReferences");
    }

    [Theory]
    [InlineData("issues(states: OPEN", "{", "api graphql")]
    [InlineData("issues(states: OPEN", /*lang=json,strict*/ """{"data":null}""", "api graphql")]
    [InlineData("issues(states: OPEN", /*lang=json,strict*/ """{"data":{"repository":{"issues":{"nodes":[{"number":"seven"}]}}}}""", "api graphql")]
    [InlineData("milestones", /*lang=json,strict*/ """[{"title":7}]""", "api --paginate")]
    [InlineData("milestones", /*lang=json,strict*/ """{"title":"not a list"}""", "api --paginate")]
    [InlineData("pr list", /*lang=json,strict*/ """[{"number":401}]""", "pr list")]
    [InlineData("pr list", /*lang=json,strict*/ """[{"number":"401"}]""", "pr list")]
    [InlineData("pr list", /*lang=json,strict*/ """[{"number":4.5,"title":"t","headRefName":"b","closingIssuesReferences":[]}]""", "pr list")]
    [InlineData("pr list", /*lang=json,strict*/ """[{"number":99999999999,"title":"t","headRefName":"b","closingIssuesReferences":[]}]""", "pr list")]
    public async Task AnAnswerItCannotRead_StopsTheReportWithoutBlamingTheNetwork(string call, string answer, string command)
    {
        var read = () => ReadAsync(c => c.Line.Contains(call, StringComparison.Ordinal) ? Ok(answer) : null);

        (await read.Should().ThrowAsync<GitHubException>()).Which.Should().Match<GitHubException>(e =>
            !e.Unreachable && e.Command == command && e.Error.StartsWith("an answer it cannot read: ", StringComparison.Ordinal)
            && !e.Error.Contains("unexpected call", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("labels", /*lang=json,strict*/ """{"data":{"repository":{"issue":null}}}""")]
    [InlineData("comments", /*lang=json,strict*/ """{"data":{"repository":{"issue":{"comments":{"nodes":[{"body":"x","createdAt":"soon"}]}}}}}""")]
    public async Task AConnectionPageItCannotRead_StopsTheReportWithoutBlamingTheNetwork(string connection, string answer)
    {
        var first = FirstPage.Replace($"\"{connection}\":{{\"pageInfo\":{{\"hasNextPage\":false}}", $"\"{connection}\":{{\"pageInfo\":{{\"hasNextPage\":true}}", StringComparison.Ordinal);
        var read = () => ReadAsync(c => c.Line switch
        {
            var line when line.Contains("issue(number: $number)", StringComparison.Ordinal) => Ok(answer),
            var line when line.Contains("issues(states: OPEN", StringComparison.Ordinal) => Ok(first + "\n" + SecondPage),
            _ => null,
        });

        (await read.Should().ThrowAsync<GitHubException>()).Which.Should().Match<GitHubException>(e =>
            !e.Unreachable && e.Command == "api graphql" && e.Error.StartsWith("an answer it cannot read: ", StringComparison.Ordinal)
            && !e.Error.Contains("unexpected call", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailingCall_StopsTheReportWithItsError()
    {
        var read = () => ReadAsync(_ => new ProcessResult(1, "", "it broke\n"));

        (await read.Should().ThrowAsync<GitHubException>())
            .Which.Should().Match<GitHubException>(e => e.Message == "gh api graphql failed: it broke" && e.ExitCode == 1);
    }
}
