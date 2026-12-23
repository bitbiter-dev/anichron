using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary><see cref="RepositoryPort"/> in a real checkout.</summary>
public sealed class RepositoryPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private RepositoryPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new RepositoryPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task ItReadsCommits()
    {
        var (first, second) = await repositories.CommitUiAsync();

        (await git.TopLevelAsync(Ct)).Should().Be(await GitAsync("rev-parse", "--show-toplevel"));
        (await git.MergeBaseAsync("master", Ct)).Should().Be(await GitAsync("rev-parse", "master"));
        (await git.HasCommitAsync(first, Ct)).Should().BeTrue();
        (await git.HeadAsync(Ct)).Should().Be(second);
        (await git.HeadTreeAsync(Ct)).Should().Be(await GitAsync("rev-parse", "HEAD^{tree}"));
        (await git.HasParentAsync(Ct)).Should().BeTrue();
        (await git.IsAncestorOfHeadAsync(first, Ct)).Should().BeTrue();
        (await git.DepthAsync(first, Ct)).Should().Be(3);
        (await git.DiffersAsync(first, second, ["src/Anichron.UI"], Ct)).Should().BeTrue();
        (await git.FingerprintAsync(first, ["src/Anichron.UI/package.json"], [], Ct))
            .Should().Be(await git.FingerprintAsync(second, ["src/Anichron.UI/package.json"], [], Ct)).And.HaveLength(40);
    }

    [Fact]
    public async Task ItReadsFiles()
    {
        var (first, _) = await repositories.CommitUiAsync();
        repositories.Write("src/Anichron.UI/src/a.ts", "export const a = 3;\n");
        repositories.Write("before", "one\n");
        repositories.Write("after", "two\n");

        (await git.ChangedAsync(first, ["src/Anichron.UI"], deleted: true, Ct)).Should().Equal("src/Anichron.UI/src/a.ts");
        (await git.ShowAsync(first, "src/Anichron.UI/src/a.ts", Ct)).Should().Be("export const a = 1;\n");
        (await git.WorkingTextAsync("src/Anichron.UI/src/a.ts", Ct)).Should().Be("export const a = 3;\n");
        (await git.IsDirtyAsync(["src/Anichron.UI"], Ct)).Should().BeTrue();
        (await git.TrackedAsync("src/Anichron.UI/src", Ct)).Should().Equal("src/Anichron.UI/src/a.ts");
        (await git.DiffFilesAsync(Path.Combine(repositories.Worktree, "before"), Path.Combine(repositories.Worktree, "after"), Ct))
            .Should().Contain("-one").And.Contain("+two");
    }
}
