using Anichron.Tools.Done;
using Anichron.Tools.Tests.Unit.Land;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Done;

public sealed class ReviewGitTests : IAsyncLifetime
{
    private GitRepositories repositories = null!;
    private ReviewGit git = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new ReviewGit(new BoundedRunner(), repositories.Worktree, TextWriter.Null);
    }

    public ValueTask DisposeAsync()
    {
        repositories.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AGitCallThatFails_ThrowsNamingItAndWhatGitSaid()
        => (await FluentActions.Awaiting(() => git.CommitsAfterAsync("0000000000000000000000000000000000000001", Ct))
                .Should().ThrowAsync<ReviewGitException>())
            .Which.Message.Should().StartWith("git rev-list failed: fatal: ").And.NotEndWith("\n");
}
