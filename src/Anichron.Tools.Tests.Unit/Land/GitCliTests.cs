using Anichron.Tools.Land;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class GitCliTests : IAsyncLifetime
{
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
            $"#!/bin/sh\n[ \"$1 $2\" = '--resolved {repositories.Head0}' ] || exit 9\n{string.Concat(merges.Select(merge => $"echo '{merge}'\n"))}echo 'on stderr' >&2\nexit {exitCode}\n");
        await new BoundedRunner().RunAsync("chmod", ["+x", script], repositories.Main, CancellationToken.None);
    }

    private async Task<string> MergeMasterAsync()
    {
        (await git.FetchMasterAsync()).Should().BeTrue();
        (await git.MergeMasterAsync()).Should().BeTrue();
        return await git.HeadAsync();
    }

    private async Task<string> ConflictingMasterAsync()
    {
        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "mine\n", "mine");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        (await git.FetchMasterAsync()).Should().BeTrue();
        return await GitAsync("rev-parse", "HEAD");
    }

    [Fact]
    public async Task Branch_IsTheCheckedOutBranch() => (await git.BranchAsync()).Should().Be("feature");

    [Fact]
    public async Task Branch_OnADetachedHead_IsNull()
    {
        await GitAsync("checkout", "-q", "--detach");

        (await git.BranchAsync()).Should().BeNull();
    }

    [Fact]
    public async Task IsClean_ForACommittedWorktree_IsTrue() => (await git.IsCleanAsync()).Should().BeTrue();

    [Fact]
    public async Task IsClean_WithAnUntrackedFile_IsFalse()
    {
        await File.WriteAllTextAsync(Path.Combine(repositories.Worktree, "new.txt"), "new", TestContext.Current.CancellationToken);

        (await git.IsCleanAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Head_IsTheFullSha() => (await git.HeadAsync()).Should().Be(repositories.Head0);

    [Fact]
    public async Task AGitCallThatShouldNotFail_ThrowsWithWhatGitPrinted()
    {
        var outside = new GitCli(new BoundedRunner(), Path.GetTempPath(), log);

        var act = outside.HeadAsync;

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

        (await git.MergeMasterAsync()).Should().BeFalse();

        (await git.HeadAsync()).Should().Be(before);
        (await git.IsCleanAsync()).Should().BeTrue();
        log.ToString().Should().Contain("CONFLICT (content): Merge conflict in shared.txt");
    }

    [Fact]
    public async Task FetchMaster_WithNoOrigin_FailsAndShowsWhy()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        (await git.FetchMasterAsync()).Should().BeFalse();

        log.ToString().Should().Contain("missing.git");
    }

    [Fact]
    public async Task MergesReviewed_RunsTheCheckAgainstOriginMasterAndShowsItsOutput()
    {
        await repositories.MergeReviewAsync(0);

        (await git.MergesReviewedAsync()).Should().BeTrue();

        log.ToString().Should().Be("args: --check origin/master\non stderr\n");
    }

    [Fact]
    public async Task MergesReviewed_AFailedCheck_IsFalse()
    {
        await repositories.MergeReviewAsync(1);

        (await git.MergesReviewedAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task ResolvedMerges_AreTheMergesTheMainCheckoutsScriptPrints_ShowingItsErrors()
    {
        var merge = (await MergeMasterAsync())[..7];
        await ResolvedReviewAsync(0, merge);

        (await git.ResolvedMergesAsync(repositories.Head0)).Should().Equal(merge);
        log.ToString().Should().Be("on stderr\n");
    }

    [Fact]
    public async Task ResolvedMerges_AFailedScript_ThrowsAfterShowingWhy()
    {
        await ResolvedReviewAsync(2);

        var act = () => git.ResolvedMergesAsync(repositories.Head0);

        (await act.Should().ThrowAsync<GitException>()).Which.Message.Should().Be("scripts/merge-review.sh --resolved failed: on stderr");
        log.ToString().Should().Be("on stderr\n");
    }

    [Fact]
    public async Task RemoteHead_IsThePushedSha() => (await git.RemoteHeadAsync("feature")).Should().Be(repositories.Head0);

    [Fact]
    public async Task RemoteHead_OfABranchNeverPushed_IsNull() => (await git.RemoteHeadAsync("other")).Should().BeNull();

    [Fact]
    public async Task RemoteHead_WithNoOrigin_Throws()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        var act = () => git.RemoteHeadAsync("feature");

        await act.Should().ThrowAsync<GitException>();
    }

    [Fact]
    public async Task Push_PushesTheBranchAndSetsItsUpstream()
    {
        var merged = await MergeMasterAsync();

        (await git.PushAsync("feature")).Should().BeTrue();

        (await git.RemoteHeadAsync("feature")).Should().Be(merged);
        (await GitAsync("rev-parse", "--abbrev-ref", "feature@{upstream}")).Should().Be("origin/feature");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task Push_ThatIsRejected_FailsAndShowsWhy()
    {
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:feature", "--force");

        (await git.PushAsync("feature")).Should().BeFalse();

        log.ToString().Should().Contain("rejected");
    }

    [Fact]
    public async Task MergesCleanly_AHeadWithoutConflict_IsTrue()
    {
        (await git.FetchMasterAsync()).Should().BeTrue();

        (await git.MergesCleanlyAsync(repositories.Head0)).Should().BeTrue();
    }

    [Fact]
    public async Task MergesCleanly_AHeadThatConflicts_IsFalse()
        => (await git.MergesCleanlyAsync(await ConflictingMasterAsync())).Should().BeFalse();

    [Fact]
    public async Task IsAncestorOfHead_IsTrueOnlyForTheBranchsHistory()
    {
        (await git.IsAncestorOfHeadAsync(repositories.Head0)).Should().BeTrue();
        (await git.IsAncestorOfHeadAsync(await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD"))).Should().BeFalse();
        (await git.IsAncestorOfHeadAsync("0123456789abcdef0123456789abcdef01234567")).Should().BeFalse();
    }

    [Fact]
    public async Task Show_ReadsAFileAtARevision_OrNothing()
    {
        (await git.ShowAsync("HEAD", "feature.txt")).Should().Be("feature\n");
        (await git.ShowAsync("HEAD", "missing.txt")).Should().BeNull();
    }

    [Fact]
    public async Task CommitsAfter_AreTheNonMergeCommitsNotOnMaster()
    {
        await MergeMasterAsync();
        var fix = await repositories.CommitAsync(repositories.Worktree, "fix.txt", "fix\n", "fix after the review");

        (await git.CommitsAfterAsync(repositories.Head0)).Should().Equal($"{fix[..7]} fix after the review");
    }

    [Fact]
    public async Task CommitsAfter_OnlyAMergeOfMaster_IsEmpty()
    {
        await MergeMasterAsync();

        (await git.CommitsAfterAsync(repositories.Head0)).Should().BeEmpty();
    }

    [Fact]
    public async Task TopLevelAndMainCheckout_AreTheWorktreeAndTheCloneItBelongsTo()
    {
        (await git.TopLevelAsync()).Should().EndWith("/wt").And.Be(await GitAsync("rev-parse", "--show-toplevel"));
        (await git.MainCheckoutAsync()).Should().EndWith("/main").And.NotContain("\n");
    }

    [Fact]
    public async Task CleaningUp_RemovesTheWorktreeItRunsFromAndTheLocalBranchOnly()
    {
        var main = await OursAsync(git.MainCheckoutAsync);
        var top = await OursAsync(git.TopLevelAsync);

        (await git.RemoveWorktreeAsync(main, top)).Should().BeTrue();
        (await git.DeleteBranchAsync(main, "feature")).Should().BeTrue();
        (await git.PruneAsync(main)).Should().BeTrue();

        Directory.Exists(repositories.Worktree).Should().BeFalse("the worktree goes, ignored build output included");
        (await repositories.GitAsync(main, "branch", "--list", "feature")).Should().BeEmpty();
        (await repositories.GitAsync(repositories.Origin, "branch", "--list", "feature")).Should().Contain("feature");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task CleaningUp_EachStepThatFails_IsFalse()
    {
        var main = await OursAsync(git.MainCheckoutAsync);
        await repositories.GitAsync(main, "remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        (await git.RemoveWorktreeAsync(main, Path.Combine(main, "nowhere"))).Should().BeFalse();
        (await git.DeleteBranchAsync(main, "nothing")).Should().BeFalse();
        (await git.PruneAsync(main)).Should().BeFalse();
    }
}
