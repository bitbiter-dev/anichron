using Anichron.Tools.ArchReview;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.ArchReview;

public sealed class ReviewGitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private ReviewGitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new ReviewGitPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    [Fact]
    public async Task FetchedMaster_IsKnownByItsFullSha()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();

        var master = await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD");
        (await git.ResolveAsync("origin/master", Ct)).Should().Be(master);
        (await git.ResolveAsync(master[..8], Ct)).Should().Be(master);
        (await git.ResolveAsync("no-such", Ct)).Should().BeNull();
        (await git.ResolveAsync("HEAD^{tree}", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Ancestry_RunsFromTheOlderToTheNewer()
    {
        var older = await repositories.WorktreeGitAsync("rev-parse", "HEAD^");

        (await git.IsAncestorAsync(older, repositories.Head0, Ct)).Should().BeTrue();
        (await git.IsAncestorAsync(repositories.Head0, older, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task APushedReview_IsAmongTheReviewRefs_AndNoBranchIs()
    {
        var older = await repositories.WorktreeGitAsync("rev-parse", "HEAD^");
        (await git.ReviewRefsAsync(Ct)).Should().BeEmpty();

        (await git.PushAsync(older, "refs/arch-review/2026-01-01", Ct)).Should().BeTrue();
        (await git.PushAsync(repositories.Head0, "refs/arch-review/2026-01-02", Ct)).Should().BeTrue();

        (await git.ReviewRefsAsync(Ct)).Should().Equal(new Dictionary<string, string>
        {
            ["refs/arch-review/2026-01-01"] = older,
            ["refs/arch-review/2026-01-02"] = repositories.Head0,
        });
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ARejectedPush_FailsAndShowsWhy()
    {
        (await git.PushAsync("no-such", "refs/arch-review/2026-01-01", Ct)).Should().BeFalse();

        log.ToString().Should().Contain("no-such");
    }
}
