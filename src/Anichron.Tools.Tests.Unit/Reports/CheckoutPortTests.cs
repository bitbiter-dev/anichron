using Anichron.Tools.Reports;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Reports;

/// <summary><see cref="CheckoutPort"/> in a real checkout.</summary>
public sealed class CheckoutPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private CheckoutPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new CheckoutPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task ItIsTheCheckoutsTopLevel() => (await git.TopLevelAsync(Ct)).Should().Be(await GitAsync("rev-parse", "--show-toplevel"));
}
