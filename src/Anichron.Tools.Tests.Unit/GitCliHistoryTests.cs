using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on commits: HEAD, branches, merge-bases, ancestry and depth.</summary>
public sealed class GitCliHistoryTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitRepositories repositories = null!;
    private GitCli git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new GitCli(new BoundedRunner(), repositories.Worktree, TextWriter.Null);
    }

    public ValueTask DisposeAsync()
    {
        repositories.Dispose();
        return ValueTask.CompletedTask;
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task Head_IsTheFullSha() => (await git.HeadAsync(Ct)).Should().Be(repositories.Head0);

    [Fact]
    public async Task HeadTree_IsHeadsTree() => (await git.HeadTreeAsync(Ct)).Should().Be(await GitAsync("rev-parse", "HEAD^{tree}"));

    [Fact]
    public async Task AParent_IsThereFromTheSecondCommit()
    {
        (await git.HasParentAsync(Ct)).Should().BeTrue();

        await GitAsync("checkout", "-q", "HEAD~1");

        (await git.HasParentAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task ACommitThisCheckoutHas_IsKnown()
    {
        (await git.HasCommitAsync(repositories.Head0, Ct)).Should().BeTrue();
        (await git.HasCommitAsync("0123456789abcdef0123456789abcdef01234567", Ct)).Should().BeFalse();
        (await git.HasCommitAsync(await GitAsync("rev-parse", "HEAD^{tree}"), Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Branch_IsTheCheckedOutBranch() => (await git.BranchAsync(Ct)).Should().Be("feature");

    [Fact]
    public async Task Branch_OnADetachedHead_IsNull()
    {
        await GitAsync("checkout", "-q", "--detach");

        (await git.BranchAsync(Ct)).Should().BeNull();
    }

    [Fact]
    public async Task MergeBase_IsWhereHeadLeftTheRef()
    {
        await GitAsync("fetch", "-q", "origin", "master");
        var forked = await GitAsync("rev-parse", "HEAD~1");
        await repositories.CommitAsync(repositories.Worktree, "later.txt", "later\n", "later");

        (await git.MergeBaseAsync("origin/master", Ct)).Should().Be(forked);
    }

    [Fact]
    public async Task MergeBase_WithoutOne_IsNull()
    {
        await GitAsync("checkout", "-q", "--orphan", "alone");
        await repositories.CommitAsync(repositories.Worktree, "alone.txt", "alone\n", "alone");

        (await git.MergeBaseAsync("origin/master", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task MergeBase_OfAnUnknownRef_IsNull() => (await git.MergeBaseAsync("no-such-ref", Ct)).Should().BeNull();

    [Fact]
    public async Task IsAncestorOfHead_IsTrueOnlyForTheBranchsHistory()
    {
        (await git.IsAncestorOfHeadAsync(repositories.Head0, Ct)).Should().BeTrue();
        (await git.IsAncestorOfHeadAsync(await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD"), Ct)).Should().BeFalse();
        (await git.IsAncestorOfHeadAsync("0123456789abcdef0123456789abcdef01234567", Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Depth_CountsTheCommitItself()
    {
        (await git.DepthAsync(await GitAsync("rev-parse", "HEAD~1"), Ct)).Should().Be(1);
        (await git.DepthAsync(repositories.Head0, Ct)).Should().Be(2);
    }

    [Fact]
    public async Task CommitsBehindMaster_CountsWhatOriginMasterHasThatTheRevisionHasNot()
    {
        await GitAsync("fetch", "-q", "origin", "master");

        (await git.CommitsBehindMasterAsync(repositories.Head0, Ct)).Should().Be(1);
        (await git.CommitsBehindMasterAsync("origin/master", Ct)).Should().Be(0);
    }

    [Fact]
    public async Task CommitsBehindMaster_OfARevisionGitDoesNotKnow_IsNull()
        => (await git.CommitsBehindMasterAsync("no-such-revision", Ct)).Should().BeNull();
}
