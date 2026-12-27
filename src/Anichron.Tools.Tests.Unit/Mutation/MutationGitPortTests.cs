using Anichron.Tools.Mutation;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary><see cref="MutationGitPort"/> in a real checkout.</summary>
public sealed class MutationGitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private MutationGitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new MutationGitPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task ItReadsWhatChangedSinceTheMergeBase()
    {
        var mergeBase = await GitAsync("rev-parse", "HEAD~1");
        repositories.Write("src/New.cs", "class New {}");

        (await git.TopLevelAsync(Ct)).Should().Be(await GitAsync("rev-parse", "--show-toplevel"));
        (await git.MergeBaseAsync("master", Ct)).Should().Be(mergeBase);
        (await git.ChangedAsync(mergeBase, ["."], deleted: false, Ct)).Should().Equal("feature.txt", "src/New.cs");
        (await git.ShowAsync(mergeBase, "shared.txt", Ct)).Should().Be("one\n");
        (await git.HasCommitAsync(mergeBase, Ct)).Should().BeTrue();
        (await git.HasCommitAsync(new string('a', 40), Ct)).Should().BeFalse();
    }
}
