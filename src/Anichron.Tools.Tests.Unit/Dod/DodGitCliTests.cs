using Anichron.Tools.Dod;
using Anichron.Tools.Tests.Unit.Land;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class DodGitCliTests : IAsyncLifetime
{
    private readonly BoundedRunner runner = new();
    private GitRepositories repositories = null!;
    private DodGitCli git = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new DodGitCli(runner, repositories.Worktree);
    }

    public ValueTask DisposeAsync()
    {
        repositories.Dispose();
        return ValueTask.CompletedTask;
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.GitAsync(repositories.Worktree, arguments);

    private Task<string> CommitAsync(string file, string content, string message)
        => repositories.CommitAsync(repositories.Worktree, file, content, message);

    private async Task MergeReviewAsync(int exitCode, params string[] lines)
    {
        var scripts = Directory.CreateDirectory(Path.Combine(repositories.Main, "scripts"));
        var script = Path.Combine(scripts.FullName, "merge-review.sh");
        await File.WriteAllTextAsync(
            script,
            $"#!/bin/sh\n[ \"$1\" = --resolved ] || exit 9\n{string.Concat(lines.Select(line => $"echo '{line}'\n"))}echo 'its reason' >&2\nexit {exitCode}\n",
            Ct);
        await runner.RunAsync("chmod", ["+x", script], repositories.Main, Ct);
    }

    [Fact]
    public async Task Head_IsTheWorktreesHead()
        => (await git.HeadAsync(Ct)).Should().Be(repositories.Head0);

    [Fact]
    public async Task MergeBase_IsWhereHeadLeftMaster()
    {
        await GitAsync("fetch", "-q", "origin", "master");
        var forked = await GitAsync("merge-base", "HEAD", "HEAD~1");

        (await git.MergeBaseAsync(Ct)).Should().Be(forked);
    }

    [Fact]
    public async Task MergeBase_FailsWithoutOne()
    {
        await GitAsync("checkout", "-q", "--orphan", "alone");
        await CommitAsync("alone.txt", "alone\n", "alone");

        await FluentActions.Awaiting(() => git.MergeBaseAsync(Ct)).Should().ThrowAsync<ToolStopException>().WithMessage("git merge-base failed: *");
    }

    [Fact]
    public async Task IsAncestorOfHead_TellsAnAncestorFromAnyOtherCommit()
    {
        var first = await GitAsync("rev-parse", "HEAD~1");
        var later = await CommitAsync("later.txt", "later\n", "later");
        await GitAsync("reset", "-q", "--hard", "HEAD~1");

        (await git.IsAncestorOfHeadAsync(first, Ct)).Should().BeTrue();
        (await git.IsAncestorOfHeadAsync(later, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Show_ReadsAFileAtARevision_OrNothing()
    {
        await CommitAsync("feature.txt", "changed\n", "change");

        (await git.ShowAsync(repositories.Head0, "feature.txt", Ct)).Should().Be("feature\n");
        (await git.ShowAsync(repositories.Head0, "missing.txt", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task List_ListsTheFilesUnderADirectory()
    {
        Directory.CreateDirectory(Path.Combine(repositories.Worktree, "docs", "adr", "deep"));
        await File.WriteAllTextAsync(Path.Combine(repositories.Worktree, "docs", "adr", "deep", "b.md"), "b", Ct);
        await CommitAsync("docs/adr/0001-a.md", "a", "adrs");

        (await git.ListAsync("HEAD", "docs/adr", Ct)).Should().Equal("docs/adr/0001-a.md", "docs/adr/deep/b.md");
    }

    [Fact]
    public async Task List_ListsEveryFileUnderTheTopLevel()
    {
        Directory.CreateDirectory(Path.Combine(repositories.Worktree, "docs"));
        await CommitAsync("docs/a.md", "a", "a doc");

        (await git.ListAsync("HEAD", ".", Ct)).Should().Contain(["docs/a.md", "feature.txt"]).And.NotContain(path => path.StartsWith("./", StringComparison.Ordinal));
    }

    [Fact]
    public async Task List_FailsOnAnUnknownRevision()
        => await FluentActions.Awaiting(() => git.ListAsync("nowhere", "docs", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("git ls-tree failed: *");

    [Fact]
    public async Task Diff_IsTheThreeDotDiff_WithoutRenamesAndWithPlainPaths()
    {
        var baseSha = await GitAsync("rev-parse", "HEAD");
        await GitAsync("mv", "feature.txt", "fëature.txt");
        await GitAsync("commit", "-q", "-m", "rename");
        var head = await GitAsync("rev-parse", "HEAD");

        var diff = await git.DiffAsync(baseSha, head, Ct);

        FileDiff.Parse(diff).Select(file => file.Path).Should().Equal("feature.txt", "fëature.txt");
    }

    [Fact]
    public async Task Diff_FailsOnAnUnknownBase()
        => await FluentActions.Awaiting(() => git.DiffAsync("0000000000000000000000000000000000000001", "HEAD", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("git diff failed: *");

    [Fact]
    public async Task ChangesAfter_AreTheBranchsCommitsAndTheResolvedMerges_OldestFirst()
    {
        var reviewed = await GitAsync("rev-parse", "HEAD");
        await CommitAsync("fix.txt", "fix\n", "a fix");
        await GitAsync("fetch", "-q", "origin", "master");
        await GitAsync("merge", "-q", "--no-edit", "origin/master");
        var merge = await GitAsync("rev-parse", "--short", "HEAD");
        await CommitAsync("later.txt", "later\n", "a later fix");
        await MergeReviewAsync(0, merge);

        var changes = await git.ChangesAfterAsync(reviewed, Ct);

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
        var reviewed = await GitAsync("rev-parse", "HEAD");
        await CommitAsync("shared.txt", "mine\n", "mine");
        await repositories.GitAsync(repositories.Other, "pull", "-q", "--no-rebase", "origin", "master");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        await GitAsync("fetch", "-q", "origin", "master");
        await runner.RunAsync("git", ["merge", "-q", "origin/master"], repositories.Worktree, Ct);
        await CommitAsync("shared.txt", "both\n", "resolved");
        await MergeReviewAsync(0, await GitAsync("rev-parse", "--short", "HEAD"));

        var changes = await git.ChangesAfterAsync(reviewed, Ct);

        FileDiff.Parse(changes[^1].Diff).Select(file => file.Path).Should().Equal("shared.txt");
    }

    [Fact]
    public async Task ChangesAfter_LeaveOutCleanMergesAndMastersCommits()
    {
        var reviewed = await GitAsync("rev-parse", "HEAD");
        await GitAsync("fetch", "-q", "origin", "master");
        await GitAsync("merge", "-q", "--no-edit", "origin/master");
        await MergeReviewAsync(0);

        (await git.ChangesAfterAsync(reviewed, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task ChangesAfter_FailsWhenTheScriptFails()
    {
        await MergeReviewAsync(1);

        await FluentActions.Awaiting(() => git.ChangesAfterAsync(repositories.Head0, Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("scripts/merge-review.sh --resolved failed: its reason");
    }
}
