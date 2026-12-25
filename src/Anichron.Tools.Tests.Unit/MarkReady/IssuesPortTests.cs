using Anichron.Tools.MarkReady;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.MarkReady;

public sealed class IssuesPortTests
{
    private const string Root = "/repo";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly IssuesPort gh;
    private IReadOnlyList<string>? arguments;

    public IssuesPortTests() => gh = new IssuesPort(new GhCli(runner, Root));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Answers(string output)
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Root, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, output, ""));

    [Fact]
    public async Task View_ReadsTheTitleAndWhatTheReadinessCheckReads()
    {
        Answers(/*lang=json,strict*/ """
            {"number":5,"url":"https://github.com/o/r/issues/5","author":{"login":"alice","is_bot":false},"title":"Stars","body":"## Design","labels":[{"name":"bug","color":"d73a4a"},{"name":"needs-triage"}],
             "comments":[{"body":"first","author":{"login":"mira"},"authorAssociation":"OWNER"},{"body":"second","author":null,"authorAssociation":"NONE"},
                         {"body":"third","authorAssociation":"MEMBER"}]}
            """);

        var issue = await gh.ViewAsync(5, Ct);

        issue.Should().BeEquivalentTo(new IssueView(
            5, "https://github.com/o/r/issues/5", "alice", "Stars", "## Design", ["bug", "needs-triage"], [new("mira", true, "first"), new(null, false, "second"), new(null, false, "third")]));
        issue.Text().Should().BeEquivalentTo(new IssueText(5, "https://github.com/o/r/issues/5", "alice", "## Design", ["bug", "needs-triage"], ["first"]));
        arguments.Should().Equal("issue", "view", "5", "--json", "number,url,author,title,body,labels,comments");
    }

    [Fact]
    public async Task View_OfAnIssueWhoseAccountIsDeleted_NamesNoAuthor()
    {
        Answers(/*lang=json,strict*/ """{"number":5,"url":"https://github.com/o/r/issues/5","author":null,"title":"Stars","body":"","labels":[],"comments":[]}""");

        (await gh.ViewAsync(5, Ct)).Author.Should().BeNull();
    }

    [Theory]
    [InlineData("alpha", true)]
    [InlineData("Alpha", true)]
    [InlineData("alph", false)]
    public async Task LabelExists_ComparesWholeNamesInAnyCase(string label, bool exists)
    {
        Answers(/*lang=json,strict*/ """[{"name":"bug"},{"name":"alpha"}]""");

        (await gh.LabelExistsAsync(label, Ct)).Should().Be(exists);

        arguments.Should().Equal("label", "list", "--limit", "1000", "--json", "name");
    }

    [Fact]
    public async Task EditLabels_AddsAndRemovesInOneCall()
    {
        Answers("https://github.com/o/r/issues/5\n");

        await gh.EditLabelsAsync(5, ["ready-for-agent", "alpha"], ["needs-triage", "needs-design"], Ct);

        arguments.Should().Equal(
            "issue", "edit", "5", "--add-label", "ready-for-agent", "--add-label", "alpha", "--remove-label", "needs-triage", "--remove-label", "needs-design");
    }

    [Fact]
    public async Task EditLabels_OnlyRemoving_AddsNothing()
    {
        Answers("");

        await gh.EditLabelsAsync(5, [], ["ready-for-agent"], Ct);

        arguments.Should().Equal("issue", "edit", "5", "--remove-label", "ready-for-agent");
    }

    [Fact]
    public async Task Labelled_IsWhenTheLabelWasPutOn_AcrossPages()
    {
        Answers("""
            [{"event":"labeled","label":{"name":"ready-for-agent"},"created_at":"2026-01-01T00:00:00Z"},
             {"event":"unlabeled","label":{"name":"ready-for-agent"},"created_at":"2026-01-02T00:00:00Z"},
             {"event":"labeled","label":{"name":"bug"},"created_at":"2026-01-03T00:00:00Z"},
             {"event":"closed","created_at":"2026-01-04T00:00:00Z"}]
            [{"event":"labeled","label":{"name":"ready-for-agent"},"created_at":"2026-01-05T00:00:00Z"}]
            """);

        (await gh.LabelledAsync(5, "ready-for-agent", Ct)).Should().Equal(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero));
        arguments.Should().Equal("api", "--paginate", "repos/{owner}/{repo}/issues/5/events?per_page=100");
    }

    [Fact]
    public async Task ReadinessRuns_AreTheBotsRunsSinceTheTimeInUtc()
    {
        Answers(/*lang=json,strict*/ """
            {"total_count":2,"workflow_runs":[{"id":1,"display_title":"Stars","status":"completed","conclusion":"skipped"},{"id":2,"display_title":"Other","status":"queued","conclusion":null}]}
            """);

        var runs = await gh.ReadinessRunsAsync(new DateTimeOffset(2026, 1, 2, 4, 4, 5, TimeSpan.FromHours(1)), Ct);

        runs.Should().Equal(new ReadinessRun("Stars", "completed", "skipped"), new ReadinessRun("Other", "queued", null));
        arguments.Should().Equal("api", "repos/{owner}/{repo}/actions/workflows/issue-readiness.yml/runs?created=>=2026-01-02T03:04:05Z&per_page=100");
    }
}
