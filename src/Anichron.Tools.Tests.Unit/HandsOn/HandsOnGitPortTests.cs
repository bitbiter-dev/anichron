using Anichron.Tools.HandsOn;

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
        git = new HandsOnGitPort(new GitCli(repositories.Runner, repositories.Worktree, log));
    }

    public async ValueTask DisposeAsync()
    {
        await repositories.DisposeAsync();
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

    [Fact]
    public async Task ItReadsTheChecksFilesOfACommit_NotThoseOfTheCheckout()
    {
        repositories.Write("tools/hands-on/checks.json", "index\n");
        repositories.Write("tools/hands-on/README.md", "readme\n");
        repositories.Write("tools/hands-on/areas/home.json", "home\n");
        repositories.Write("tools/hands-on/areas/story.json", "story\n");
        repositories.Write("tools/hands-on/areas/notes.md", "notes\n");
        var commit = await repositories.CommitAllAsync("checks");
        repositories.Write("tools/hands-on/areas/home.json", "newer\n");

        foreach (var revision in new[] { "HEAD", commit })
        {
            (await git.ChecksAtAsync(revision, Ct)).Should().BeEquivalentTo(
                new CommittedChecks(commit, "index\n", new Dictionary<string, string> { ["home"] = "home\n", ["story"] = "story\n" }));
        }
    }

    [Fact]
    public async Task ACommitWithoutChecks_HasAnEmptyIndex_AndOneGitLacksIsNone()
    {
        (await git.ChecksAtAsync(repositories.Head0, Ct)).Should().BeEquivalentTo(new CommittedChecks(repositories.Head0, "", new Dictionary<string, string>()));
        (await git.ChecksAtAsync("0123456789abcdef0123456789abcdef01234567", Ct)).Should().BeNull();
    }
}
