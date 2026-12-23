using Anichron.Tools.Land;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary><see cref="GitPort"/> in a real checkout.</summary>
public sealed class GitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private GitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new GitPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task ItReadsTheWorktree()
    {
        (await git.BranchAsync(Ct)).Should().Be("feature");
        (await git.HeadAsync(Ct)).Should().Be(repositories.Head0);
        (await git.IsDirtyAsync([], Ct)).Should().BeFalse();
        (await git.IsAncestorOfHeadAsync(await GitAsync("rev-parse", "HEAD~1"), Ct)).Should().BeTrue();
        (await git.ShowAsync("HEAD", "feature.txt", Ct)).Should().Be("feature\n");
        (await git.RemoteHeadAsync("feature", Ct)).Should().Be(repositories.Head0);
    }

    [Fact]
    public async Task ItMergesMasterInAndPushes()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
        (await git.MergesCleanlyAsync(repositories.Head0, Ct)).Should().BeTrue();
        (await git.MergeMasterAsync(Ct)).Should().BeTrue();
        await repositories.MergeReviewAsync(0);
        (await git.MergesReviewedAsync(Ct)).Should().BeTrue();
        await repositories.ResolvedReviewAsync(0);
        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Merges.Should().BeEmpty();

        (await git.PushAsync("feature", Ct)).Should().BeTrue();

        (await git.RemoteHeadAsync("feature", Ct)).Should().Be(await git.HeadAsync(Ct)).And.NotBe(repositories.Head0);
    }

    [Fact]
    public async Task ItCleansUpTheWorktree()
    {
        var main = await git.MainCheckoutAsync(Ct);
        main.Should().EndWith("/main");

        (await git.RemoveWorktreeAsync(main, await git.TopLevelAsync(Ct), Ct)).Should().BeTrue();
        (await git.DeleteBranchAsync(main, "feature", Ct)).Should().BeTrue();
        (await git.PruneAsync(main, Ct)).Should().BeTrue();

        Directory.Exists(repositories.Worktree).Should().BeFalse();
    }
}
