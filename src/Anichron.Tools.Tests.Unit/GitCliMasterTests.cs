using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on origin: fetching and merging master, the remote branch and pushing.</summary>
public sealed class GitCliMasterTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private GitCli git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new GitCli(new BoundedRunner(), repositories.Worktree, log);
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    private async Task<string> MergeMasterAsync()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
        (await git.MergeMasterAsync(Ct)).Should().BeTrue();
        return await git.HeadAsync(Ct);
    }

    private async Task<string> ConflictingMasterAsync()
    {
        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "mine\n", "mine");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
        return await GitAsync("rev-parse", "HEAD");
    }

    [Fact]
    public async Task MergeMaster_MergesOriginMasterIn()
    {
        var merged = await MergeMasterAsync();

        (await GitAsync("rev-list", "--parents", "-n", "1", merged)).Split(' ').Should().HaveCount(3);
        (await GitAsync("rev-parse", "origin/master")).Should().Be(await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task MergeMaster_AConflict_IsAbortedAndShown()
    {
        var before = await ConflictingMasterAsync();

        (await git.MergeMasterAsync(Ct)).Should().BeFalse();

        (await git.HeadAsync(Ct)).Should().Be(before);
        (await git.IsDirtyAsync([], Ct)).Should().BeFalse();
        log.ToString().Should().Contain("CONFLICT (content): Merge conflict in shared.txt");
    }

    [Fact]
    public async Task FetchMaster_WithNoOrigin_FailsAndShowsWhy()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        (await git.FetchMasterAsync(Ct)).Should().BeFalse();

        log.ToString().Should().Contain("missing.git");
    }

    [Fact]
    public async Task MergesCleanly_AHeadWithoutConflict_IsTrue()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();

        (await git.MergesCleanlyAsync(repositories.Head0, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task MergesCleanly_AHeadThatConflicts_IsFalse()
        => (await git.MergesCleanlyAsync(await ConflictingMasterAsync(), Ct)).Should().BeFalse();

    [Fact]
    public async Task RemoteHead_IsThePushedSha() => (await git.RemoteHeadAsync("feature", Ct)).Should().Be(repositories.Head0);

    [Fact]
    public async Task RemoteHead_OfABranchNeverPushed_IsNull() => (await git.RemoteHeadAsync("other", Ct)).Should().BeNull();

    [Fact]
    public async Task RemoteHead_WithNoOrigin_Throws()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        var act = () => git.RemoteHeadAsync("feature", Ct);

        await act.Should().ThrowAsync<GitException>();
    }

    [Fact]
    public async Task Push_PushesTheBranchAndSetsItsUpstream()
    {
        var merged = await MergeMasterAsync();

        (await git.PushAsync("feature", Ct)).Should().BeTrue();

        (await git.RemoteHeadAsync("feature", Ct)).Should().Be(merged);
        (await GitAsync("rev-parse", "--abbrev-ref", "feature@{upstream}")).Should().Be("origin/feature");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task Push_ThatIsRejected_FailsAndShowsWhy()
    {
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:feature", "--force");

        (await git.PushAsync("feature", Ct)).Should().BeFalse();

        log.ToString().Should().Contain("rejected");
    }
}
