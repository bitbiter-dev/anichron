using Anichron.Tools.NextWork;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.NextWork;

/// <summary><see cref="WorktreesPort"/> in a real checkout.</summary>
public sealed class WorktreesPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private WorktreesPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new WorktreesPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    [Fact]
    public async Task ItListsTheWorktreesBranches() => (await git.WorktreeBranchesAsync(Ct)).Should().Equal("master", "feature");
}
