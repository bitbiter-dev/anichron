using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class GitCliLandTests : IAsyncLifetime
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

    private Task<string> GitAsync(params string[] arguments) => repositories.GitAsync(repositories.Worktree, arguments);

    /// <summary>The checkout <paramref name="path"/> names, which must be one of the test's repositories before git runs in it.</summary>
    /// <param name="path">The code under test that returns the path.</param>
    private async Task<string> OursAsync(Func<Task<string>> path)
    {
        var checkout = await path();
        repositories.Within(checkout).Should().BeTrue($"git must not run in {checkout}");
        return checkout;
    }

    private async Task ResolvedReviewAsync(int exitCode, params string[] merges)
    {
        var scripts = Directory.CreateDirectory(Path.Combine(repositories.Main, "scripts"));
        var script = Path.Combine(scripts.FullName, "merge-review.sh");
        await File.WriteAllTextAsync(
            script,
            $"#!/bin/sh\n[ \"$1 $2\" = '--resolved {repositories.Head0}' ] || exit 9\n{string.Concat(merges.Select(merge => $"echo '{merge}'\n"))}echo 'on stderr' >&2\nexit {exitCode}\n", Ct);
        await new BoundedRunner().RunAsync("chmod", ["+x", script], repositories.Main, Ct);
    }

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
    public async Task Branch_IsTheCheckedOutBranch() => (await git.BranchAsync(Ct)).Should().Be("feature");

    [Fact]
    public async Task Branch_OnADetachedHead_IsNull()
    {
        await GitAsync("checkout", "-q", "--detach");

        (await git.BranchAsync(Ct)).Should().BeNull();
    }

    [Fact]
    public async Task IsClean_ForACommittedWorktree_IsTrue() => (await git.IsDirtyAsync([], Ct)).Should().BeFalse();

    [Fact]
    public async Task IsClean_WithAnUntrackedFile_IsFalse()
    {
        await File.WriteAllTextAsync(Path.Combine(repositories.Worktree, "new.txt"), "new", TestContext.Current.CancellationToken);

        (await git.IsDirtyAsync([], Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task Head_IsTheFullSha() => (await git.HeadAsync(Ct)).Should().Be(repositories.Head0);

    [Fact]
    public async Task AGitCallThatShouldNotFail_ThrowsWithWhatGitPrinted()
    {
        var outside = new GitCli(new BoundedRunner(), Path.GetTempPath(), log);

        var act = () => outside.HeadAsync(Ct);

        (await act.Should().ThrowAsync<GitException>()).Which.Message
            .Should().StartWith("git rev-parse failed: fatal: not a git repository").And.NotEndWith("\n");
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
        await ResolvedReviewAsync(0, merge);

        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Merges.Select(resolved => resolved.Short).Should().Equal(merge);
        log.ToString().Should().Be("on stderr\n");
    }

    [Fact]
    public async Task ChangeSince_AFailedScript_ThrowsAfterShowingWhy()
    {
        await ResolvedReviewAsync(2);

        var act = () => git.ChangeSinceAsync(repositories.Head0, Ct);

        (await act.Should().ThrowAsync<MergeReviewException>()).Which.Message.Should().Be("scripts/merge-review.sh --resolved failed: on stderr");
        log.ToString().Should().Be("on stderr\n");
    }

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
    public async Task IsAncestorOfHead_IsTrueOnlyForTheBranchsHistory()
    {
        (await git.IsAncestorOfHeadAsync(repositories.Head0, Ct)).Should().BeTrue();
        (await git.IsAncestorOfHeadAsync(await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD"), Ct)).Should().BeFalse();
        (await git.IsAncestorOfHeadAsync("0123456789abcdef0123456789abcdef01234567", Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Show_ReadsAFileAtARevision_OrNothing()
    {
        (await git.ShowAsync("HEAD", "feature.txt", Ct)).Should().Be("feature\n");
        (await git.ShowAsync("HEAD", "missing.txt", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Show_OfACommitGitDoesNotHave_ThrowsNamingWhatGitSaid()
        => (await FluentActions.Awaiting(() => git.ShowAsync("0000000000000000000000000000000000000001", "feature.txt", Ct))
                .Should().ThrowAsync<GitException>())
            .Which.Message.Should().StartWith("git ls-tree failed: fatal: ").And.NotEndWith("\n");

    [Fact]
    public async Task ChangeSince_CommitsAreTheNonMergeCommitsNotOnMaster()
    {
        await MergeMasterAsync();
        var fix = await repositories.CommitAsync(repositories.Worktree, "fix.txt", "fix\n", "fix after the review");

        await ResolvedReviewAsync(0);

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
        await ResolvedReviewAsync(0);

        (await git.ChangeSinceAsync(repositories.Head0, Ct)).Commits.Should().BeEmpty();
    }

    [Fact]
    public async Task TopLevelAndMainCheckout_AreTheWorktreeAndTheCloneItBelongsTo()
    {
        (await git.TopLevelAsync(Ct)).Should().EndWith("/wt").And.Be(await GitAsync("rev-parse", "--show-toplevel"));
        (await git.MainCheckoutAsync(Ct)).Should().EndWith("/main").And.NotContain("\n");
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

    [Fact]
    public async Task CommitsBehindMaster_CountsWhatOriginMasterHasThatTheRevisionHasNot()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();

        (await git.CommitsBehindMasterAsync(repositories.Head0, Ct)).Should().Be(1);
        (await git.CommitsBehindMasterAsync("origin/master", Ct)).Should().Be(0);
    }

    [Fact]
    public async Task CommitsBehindMaster_OfARevisionGitDoesNotKnow_IsNull()
        => (await git.CommitsBehindMasterAsync("no-such-revision", Ct)).Should().BeNull();

    [Fact]
    public async Task WorktreeBranches_AreTheBranchOfEachWorktreeThatHasOne()
    {
        await repositories.GitAsync(repositories.Main, "worktree", "add", "-q", "--detach", Path.Combine(repositories.Other, "..", "detached"));

        (await git.WorktreeBranchesAsync(Ct)).Should().Equal("master", "feature");
    }
}
