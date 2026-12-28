using Anichron.Tools.HandsOn;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary><see cref="HandsOnGitPort"/> in a real checkout.</summary>
public sealed class HandsOnGitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private HandsOnGitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new HandsOnGitPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    [Fact]
    public async Task ItCountsHowFarARevisionIsBehindMaster()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();

        (await git.CommitsBehindMasterAsync(repositories.Head0, Ct)).Should().Be(1);
    }

    [Fact]
    public async Task ItTellsWhetherARevisionHasACommit()
    {
        (await git.HasCommitAsync(repositories.Head0, $"{repositories.Head0}^", Ct)).Should().BeTrue();
        (await git.HasCommitAsync($"{repositories.Head0}^", repositories.Head0, Ct)).Should().BeFalse();
        (await git.HasCommitAsync("0123456789abcdef0123456789abcdef01234567", $"{repositories.Head0}^", Ct)).Should().BeFalse();
    }
}
