using Anichron.Tools.Dod;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class DodGhCliTests
{
    private const string Worktree = "/repo/wt";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly DodGhCli gh;
    private IReadOnlyList<string>? arguments;

    public DodGhCliTests() => gh = new DodGhCli(runner, Worktree);

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Worktree, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task PullRequest_ReadsTheHeadBaseTextCommentsAndClosedIssues()
    {
        Answers(/*lang=json,strict*/ """
            {"headRefOid":"h","title":"t","body":"x",
             "comments":[{"author":{"login":"ann"},"body":"one","url":"u1"},{"author":null,"body":"two","url":"u2"}],
             "closingIssuesReferences":[{"number":7},{"number":9}]}
            """);

        (await gh.PullRequestAsync(42, CancellationToken.None)).Should().BeEquivalentTo(
            new PullRequest("h", "t", "x", [new Comment("ann", "one", "u1"), new Comment("", "two", "u2")], [7, 9]));
        arguments.Should().Equal("pr", "view", "42", "--json", "headRefOid,title,body,comments,closingIssuesReferences");
    }

    [Fact]
    public async Task Issue_ReadsItsTextAndComments()
    {
        Answers(/*lang=json,strict*/ """{"number":7,"title":"t","body":"x","comments":[{"author":{"login":"ann"},"body":"one","url":"u1"}]}""");

        (await gh.IssueAsync(7, CancellationToken.None)).Should().BeEquivalentTo(
            new Issue(7, "t", "x", [new Comment("ann", "one", "u1")]));
        arguments.Should().Equal("issue", "view", "7", "--json", "number,title,body,comments");
    }

    [Fact]
    public async Task EditBody_PassesTheBodyInAFile_AndRemovesIt()
    {
        string? file = null;
        string? written = null;
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Worktree, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                arguments = call.Arg<IReadOnlyList<string>>();
                file = arguments[^1];
                written = File.ReadAllText(file);
                return new ProcessResult(0, "", "");
            });

        await gh.EditBodyAsync(42, "## Done\n", CancellationToken.None);

        arguments.Should().Equal("pr", "edit", "42", "--body-file", file);
        written.Should().Be("## Done\n");
        Directory.Exists(Path.GetDirectoryName(file)).Should().BeFalse();
    }

    [Fact]
    public async Task EditBody_RemovesTheFile_WhenGhFails()
    {
        Answers("", 1, "nope\n");

        await FluentActions.Awaiting(() => gh.EditBodyAsync(42, "x", CancellationToken.None))
            .Should().ThrowAsync<ToolStopException>().WithMessage("gh pr edit failed: nope");
        Directory.Exists(Path.GetDirectoryName(arguments![^1])).Should().BeFalse();
    }

    [Fact]
    public async Task AFailedCall_StopsWithGhsReason()
    {
        Answers("", 1, "no pull requests found\n");

        await FluentActions.Awaiting(() => gh.PullRequestAsync(42, CancellationToken.None))
            .Should().ThrowAsync<ToolStopException>().WithMessage("gh pr view failed: no pull requests found");
    }
}
