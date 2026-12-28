using Anichron.Tools.Dod;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Dod;

/// <summary><see cref="DodGitPort"/> in a real checkout.</summary>
public sealed class DodGitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private DodGitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new DodGitPort(new GitCli(new BoundedRunner(), repositories.Worktree, log));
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
        var forked = await GitAsync("rev-parse", "HEAD~1");
        await GitAsync("fetch", "-q", "origin", "master");

        (await git.HeadAsync(Ct)).Should().Be(repositories.Head0);
        (await git.IsAncestorOfHeadAsync(forked, Ct)).Should().BeTrue();
        (await git.ShowAsync(forked, "shared.txt", Ct)).Should().Be("one\n");
        (await git.ListAsync("HEAD", ".", Ct)).Should().Equal(".gitignore", "feature.txt", "shared.txt");
        (await git.MergeBaseAsync("origin/master", Ct)).Should().Be(forked);
        FileDiff.Parse(await git.DiffAsync(forked, "HEAD", Ct)).Select(file => file.Path).Should().Equal("feature.txt");
    }

    [Fact]
    public async Task TheWorkingTree_HoldsWhatIsNotCommitted_WithoutWhatIsDeletedOrIgnored()
    {
        repositories.Write("docs/new.txt", "new\n");
        repositories.Write("shared.txt", "changed\n");
        repositories.Write("bin/ignored.txt", "ignored\n");
        File.Delete(Path.Combine(repositories.Worktree, "feature.txt"));

        (await git.ListAsync(IDodGit.WorkingTree, ".", Ct)).Should().Equal(".gitignore", "docs/new.txt", "shared.txt");
        (await git.ListAsync(IDodGit.WorkingTree, "docs", Ct)).Should().Equal("docs/new.txt");
        (await git.ShowAsync(IDodGit.WorkingTree, "shared.txt", Ct)).Should().Be("changed\n");
        (await git.ShowAsync(IDodGit.WorkingTree, "feature.txt", Ct)).Should().BeNull();
        (await git.ListAsync("HEAD", ".", Ct)).Should().Equal(".gitignore", "feature.txt", "shared.txt");
        (await git.ShowAsync("HEAD", "shared.txt", Ct)).Should().Be("one\n");
    }

    [Fact]
    public async Task ChangesAfter_AreTheBranchsCommitsAndTheResolvedMerges_OldestFirst()
    {
        await repositories.CommitAsync(repositories.Worktree, "fix.txt", "fix\n", "a fix");
        await GitAsync("fetch", "-q", "origin", "master");
        await GitAsync("merge", "-q", "--no-edit", "origin/master");
        var merge = await GitAsync("rev-parse", "--short", "HEAD");
        await repositories.CommitAsync(repositories.Worktree, "later.txt", "later\n", "a later fix");
        await repositories.ResolvedReviewAsync(0, merge);

        var changes = await git.ChangesAfterAsync(repositories.Head0, Ct);

        changes.Select(change => (change.Commit.Length, change.Subject)).Should().Equal(
            (7, "a fix"), (7, "Merge remote-tracking branch 'origin/master' into feature"), (7, "a later fix"));
        changes[1].Commit.Should().Be(merge);
        FileDiff.Parse(changes[0].Diff).Select(file => file.Path).Should().Equal("fix.txt");
        changes[1].Diff.Should().BeEmpty("a clean merge's remerge-diff is empty");
        FileDiff.Parse(changes[2].Diff).Select(file => file.Path).Should().Equal("later.txt");
    }

    [Fact]
    public async Task ChangesAfter_ShowAResolvedMergeAsItsRemergeDiff()
    {
        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "mine\n", "mine");
        await repositories.GitAsync(repositories.Other, "pull", "-q", "--no-rebase", "origin", "master");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        await GitAsync("fetch", "-q", "origin", "master");
        await new BoundedRunner().RunAsync("git", ["merge", "-q", "origin/master"], repositories.Worktree, Ct);
        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "both\n", "resolved");
        await repositories.ResolvedReviewAsync(0, await GitAsync("rev-parse", "--short", "HEAD"));

        var changes = await git.ChangesAfterAsync(repositories.Head0, Ct);

        FileDiff.Parse(changes[^1].Diff).Select(file => file.Path).Should().Equal("shared.txt");
    }

    [Fact]
    public async Task ChangesAfter_LeaveOutCleanMergesAndMastersCommits()
    {
        await GitAsync("fetch", "-q", "origin", "master");
        await GitAsync("merge", "-q", "--no-edit", "origin/master");
        await repositories.ResolvedReviewAsync(0);

        (await git.ChangesAfterAsync(repositories.Head0, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task ChangesAfter_FailsWhenTheScriptFails()
    {
        await repositories.ResolvedReviewAsync(1);

        await FluentActions.Awaiting(() => git.ChangesAfterAsync(repositories.Head0, Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("scripts/merge-review.sh --resolved failed (above)");
    }
}
