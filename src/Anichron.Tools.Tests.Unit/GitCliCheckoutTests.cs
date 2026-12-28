using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on where it runs: the top level, the main checkout and the worktrees.</summary>
public sealed class GitCliCheckoutTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private readonly BoundedRunner runner = new();
    private GitRepositories repositories = null!;
    private GitCli git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new GitCli(runner, repositories.Worktree, log);
    }

    public async ValueTask DisposeAsync()
    {
        repositories.Dispose();
        await log.DisposeAsync();
    }

    /// <summary>The checkout <paramref name="path"/> names, which must be one of the test's repositories before git runs in it.</summary>
    /// <param name="path">The code under test that returns the path.</param>
    private async Task<string> OursAsync(Func<Task<string>> path)
    {
        var checkout = await path();
        repositories.Within(checkout).Should().BeTrue($"git must not run in {checkout}");
        return checkout;
    }

    [Fact]
    public async Task TopLevel_IsTheCheckoutsFromAnyFolderInIt()
    {
        repositories.Write("src/App/Foo.cs", "class Foo {}");

        (await new GitCli(runner, Path.Combine(repositories.Worktree, "src", "App"), log).TopLevelAsync(Ct))
            .Should().EndWith("/wt").And.Be(await repositories.WorktreeGitAsync("rev-parse", "--show-toplevel"));
    }

    [Fact]
    public async Task TopLevel_IsAskedOnce()
    {
        var counted = Substitute.For<IProcessRunner>();
        counted.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "/repo\n", ""));
        var counting = new GitCli(counted, "/somewhere", TextWriter.Null);

        await counting.TopLevelAsync(Ct);
        (await counting.TopLevelAsync(Ct)).Should().Be("/repo");
        await counting.HeadAsync(Ct);

        await counted.Received(1).RunAsync(
            "git", Arg.Is<IReadOnlyList<string>>(args => args.Contains("--show-toplevel")), "/somewhere", Arg.Any<CancellationToken>());
        await counted.Received(1).RunAsync(
            "git", Arg.Is<IReadOnlyList<string>>(args => args.Contains("HEAD")), "/repo", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACallOutsideACheckout_ThrowsWithWhatGitPrinted()
    {
        using var elsewhere = new ScratchDirectory(Path.GetTempPath(), "not-a-repository-");

        var act = () => new GitCli(runner, elsewhere.Path, log).HeadAsync(Ct);

        (await act.Should().ThrowAsync<GitException>()).Which.Message
            .Should().StartWith("git rev-parse failed: fatal: not a git repository").And.NotEndWith("\n");
    }

    [Fact]
    public async Task TopLevelAndMainCheckout_AreTheWorktreeAndTheCloneItBelongsTo()
    {
        (await git.TopLevelAsync(Ct)).Should().EndWith("/wt").And.Be(await repositories.WorktreeGitAsync("rev-parse", "--show-toplevel"));
        (await git.MainCheckoutAsync(Ct)).Should().EndWith("/main").And.NotContain("\n");
    }

    [Fact]
    public async Task TheCommonDirectory_IsTheMainCheckoutsGitDirectory_FromAWorktreeToo()
        => (await git.CommonDirectoryAsync(Ct)).Should().EndWith("/main/.git").And.Be(
            await repositories.GitAsync(repositories.Main, "rev-parse", "--path-format=absolute", "--git-common-dir"));

    [Fact]
    public async Task TheDirectory_IsTheCheckoutsOwn()
        => (await git.DirectoryAsync(Ct)).Should().EndWith("/main/.git/worktrees/wt");

    [Fact]
    public async Task WorktreeBranches_AreTheBranchOfEachWorktreeThatHasOne()
    {
        await repositories.GitAsync(repositories.Main, "worktree", "add", "-q", "--detach", Path.Combine(repositories.Other, "..", "detached"));

        (await git.WorktreeBranchesAsync(Ct)).Should().Equal("master", "feature");
    }

    [Fact]
    public async Task CleaningUp_RemovesTheWorktreeItRunsFromAndTheLocalBranchOnly()
    {
        var main = await OursAsync(() => git.MainCheckoutAsync(Ct));
        var top = await OursAsync(() => git.TopLevelAsync(Ct));

        (await git.RemoveWorktreeAsync(main, top, Ct)).Should().BeTrue();
        (await git.DeleteBranchAsync(main, "feature", Ct)).Should().BeTrue();
        (await git.PruneAsync(main, Ct)).Should().BeTrue();

        Directory.Exists(repositories.Worktree).Should().BeFalse("the worktree goes, ignored build output included");
        (await repositories.GitAsync(main, "branch", "--list", "feature")).Should().BeEmpty();
        (await repositories.GitAsync(repositories.Origin, "branch", "--list", "feature")).Should().Contain("feature");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task CleaningUp_EachStepThatFails_IsFalse()
    {
        var main = await OursAsync(() => git.MainCheckoutAsync(Ct));
        await repositories.GitAsync(main, "remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        (await git.RemoveWorktreeAsync(main, Path.Combine(main, "nowhere"), Ct)).Should().BeFalse();
        (await git.DeleteBranchAsync(main, "nothing", Ct)).Should().BeFalse();
        (await git.PruneAsync(main, Ct)).Should().BeFalse();
    }
}
