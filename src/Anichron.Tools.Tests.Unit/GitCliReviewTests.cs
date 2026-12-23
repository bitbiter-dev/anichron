using Anichron.Tools.Dod;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on what is reviewed: the merge review scripts, the commits after one, and their diffs.</summary>
public sealed class GitCliReviewTests : IAsyncLifetime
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

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    private async Task<string> MergeMasterAsync()
    {
        await GitAsync("fetch", "-q", "origin", "master");
        await GitAsync("merge", "-q", "--no-edit", "origin/master");
        return await GitAsync("rev-parse", "HEAD");
    }

    [Fact]
    public async Task MergesReviewed_RunsTheCheckAgainstOriginMasterAndShowsItsOutput()
    {
        await repositories.MergeReviewAsync(0);

        (await git.MergesReviewedAsync(Ct)).Should().BeTrue();

        log.ToString().Should().Be("args: --check origin/master\non stderr\n");
    }

    [Fact]
    public async Task MergesReviewed_AFailedCheck_IsFalse()
    {
        await repositories.MergeReviewAsync(1);

        (await git.MergesReviewedAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task ChangeSince_MergesAreTheMergesTheMainCheckoutsScriptPrints_ShowingItsErrors()
    {
        var merge = (await MergeMasterAsync())[..7];
        await repositories.ResolvedReviewAsync(0, merge);

        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Merges.Select(resolved => resolved.Short).Should().Equal(merge);
        log.ToString().Should().Be("on stderr\n");
    }

    [Fact]
    public async Task ChangeSince_AFailedScript_ThrowsAfterShowingWhy()
    {
        await repositories.ResolvedReviewAsync(2);

        var act = () => git.ChangeSinceAsync(repositories.Head0, Ct);

        (await act.Should().ThrowAsync<MergeReviewException>()).Which.Message.Should().Be("scripts/merge-review.sh --resolved failed: on stderr");
        log.ToString().Should().Be("on stderr\n");
    }

    [Fact]
    public async Task ChangeSince_CommitsAreTheNonMergeCommitsNotOnMaster()
    {
        await MergeMasterAsync();
        var fix = await repositories.CommitAsync(repositories.Worktree, "fix.txt", "fix\n", "fix after the review");

        await repositories.ResolvedReviewAsync(0);

        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Commits.Should().Equal(new ListedCommit(fix, fix[..7], "fix after the review"));
    }

    [Fact]
    public async Task ChangeSince_ThatGitCannotList_ThrowNamingTheCallAndWhatGitSaid()
        => (await FluentActions.Awaiting(() => git.ChangeSinceAsync("0000000000000000000000000000000000000001", Ct))
                .Should().ThrowExactlyAsync<GitException>())
            .Which.Message.Should().StartWith("git rev-list failed: fatal: ").And.NotEndWith("\n");

    [Fact]
    public async Task ChangeSince_OnlyAMergeOfMaster_HasNoCommits()
    {
        await MergeMasterAsync();
        await repositories.ResolvedReviewAsync(0);

        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Commits.Should().BeEmpty();
    }

    [Fact]
    public async Task CommitsAfter_AreEveryCommitHeadAdded_MergesIncluded_OldestFirst()
    {
        var fix = await repositories.CommitAsync(repositories.Worktree, "fix.txt", "fix\n", "a fix");
        var merge = await MergeMasterAsync();
        var later = await repositories.CommitAsync(repositories.Worktree, "later.txt", "later\n", "a later fix");

        var commits = await git.CommitsAfterAsync(repositories.Head0, Ct);

        commits.Should().HaveCount(4).And.Contain(commit => commit.Subject == "master moved");
        commits.Where(commit => commit.Subject != "master moved").Should().Equal(
            new ListedCommit(fix, fix[..7], "a fix"),
            new ListedCommit(merge, merge[..7], "Merge remote-tracking branch 'origin/master' into feature"),
            new ListedCommit(later, later[..7], "a later fix"));
        (await git.CommitsAfterAsync(later, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task CommitDiff_IsWhatTheCommitChanged_WithoutRenamesAndWithPlainPaths()
    {
        await GitAsync("mv", "feature.txt", "fëature.txt");
        var rename = await repositories.CommitAllAsync("rename");

        FileDiff.Parse(await git.CommitDiffAsync(rename, Ct)).Select(file => file.Path).Should().Equal("feature.txt", "fëature.txt");
    }

    [Fact]
    public async Task CommitDiff_OfACleanMerge_IsEmpty_AndOfAResolvedOne_IsItsResolution()
    {
        (await git.CommitDiffAsync(await MergeMasterAsync(), Ct)).Should().BeEmpty("a clean merge's remerge-diff is empty");

        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "mine\n", "mine");
        await repositories.GitAsync(repositories.Other, "pull", "-q", "--no-rebase", "origin", "master");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        await GitAsync("fetch", "-q", "origin", "master");
        await runner.RunAsync("git", ["merge", "-q", "origin/master"], repositories.Worktree, Ct);
        var resolved = await repositories.CommitAsync(repositories.Worktree, "shared.txt", "both\n", "resolved");

        FileDiff.Parse(await git.CommitDiffAsync(resolved, Ct)).Select(file => file.Path).Should().Equal("shared.txt");
    }

    [Fact]
    public async Task CommitDiff_OfACommitGitDoesNotHave_Throws()
        => await FluentActions.Awaiting(() => git.CommitDiffAsync("0000000000000000000000000000000000000001", Ct))
            .Should().ThrowAsync<GitException>().WithMessage("git show failed: *");
}
