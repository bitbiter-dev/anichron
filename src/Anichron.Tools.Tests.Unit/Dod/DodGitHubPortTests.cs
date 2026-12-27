using Anichron.Tools.Dod;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class DodGitHubPortTests
{
    private const string Worktree = "/repo/wt";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly DodGitHubPort gh;
    private IReadOnlyList<string>? arguments;

    public DodGitHubPortTests() => gh = new DodGitHubPort(new GhCli(runner, Worktree));

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task PullRequest_ReadsTheHeadBaseTextCommentsAndClosedIssues()
    {
        Answers(/*lang=json,strict*/ """
            {"headRefOid":"h","title":"t","body":"x",
             "comments":[{"author":{"login":"ann"},"authorAssociation":"OWNER","body":"one","url":"u1"},{"author":null,"authorAssociation":"NONE","body":"two","url":"u2"},
                         {"author":{"login":"bob"},"authorAssociation":"COLLABORATOR","body":"three","url":"u3"}],
             "closingIssuesReferences":[{"number":7},{"number":9}]}
            """);

        (await gh.PullRequestAsync(42, CancellationToken.None)).Should().BeEquivalentTo(
            new PullRequest("h", "t", "x", [new Comment("ann", true, "one", "u1"), new Comment("", false, "two", "u2"), new Comment("bob", false, "three", "u3")], [7, 9]));
        arguments.Should().Equal("pr", "view", "42", "--json", "headRefOid,title,body,comments,closingIssuesReferences");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"login":"app/github-actions","is_bot":true}""", "app/github-actions", true)]
    [InlineData(/*lang=json,strict*/ """{"login":"mira"}""", "mira", true)]
    [InlineData(/*lang=json,strict*/ """{"login":"anichron"}""", "anichron", false)]
    [InlineData(/*lang=json,strict*/ """{"login":"app/mira"}""", "app/mira", false)]
    [InlineData("null", "", false)]
    public async Task Issue_ReadsWhoOpenedItItsTextAndComments(string author, string login, bool counts)
    {
        Answers($$$"""{"number":7,"url":"https://github.com/mira/anichron/issues/7","author":{{{author}}},"title":"t","body":"x","comments":[{"author":{"login":"ann"},"authorAssociation":"OWNER","body":"one","url":"u1"}]}""");

        (await gh.IssueAsync(7, CancellationToken.None)).Should().BeEquivalentTo(
            new Issue(7, login, counts, "t", "x", [new Comment("ann", true, "one", "u1")]));
        arguments.Should().Equal("issue", "view", "7", "--json", "number,url,author,title,body,comments");
    }

    [Fact]
    public async Task EditBody_PassesTheBodyInAFile()
    {
        string? written = null;
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                arguments = call.Arg<IReadOnlyList<string>>();
                written = File.ReadAllText(arguments[^1]);
                return new ProcessResult(0, "", "");
            });

        await gh.EditBodyAsync(42, "## Done\n", CancellationToken.None);

        arguments.Should().Equal("pr", "edit", "42", "--body-file", arguments[^1]);
        written.Should().Be("## Done\n");
    }

    [Fact]
    public async Task AFailedCall_StopsWithGhsReason()
    {
        Answers("", 1, "no pull requests found\n");

        await FluentActions.Awaiting(() => gh.PullRequestAsync(42, CancellationToken.None))
            .Should().ThrowAsync<ToolStopException>().WithMessage("gh pr view failed: no pull requests found");
    }
}
