using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on files: at a revision, in the working tree, tracked, fingerprinted and diffed.</summary>
public sealed class GitCliFileTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BoundedRunner runner = new();
    private GitRepositories repositories = null!;
    private GitCli git = null!;
    private string first = "";
    private string second = "";

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        (first, second) = await repositories.CommitTwiceAsync();
        git = new GitCli(runner, Path.Combine(repositories.Worktree, "src"), TextWriter.Null);
    }

    public ValueTask DisposeAsync()
    {
        repositories.Dispose();
        return ValueTask.CompletedTask;
    }

    private string InWorktree(string path) => Path.Combine(repositories.Worktree, path);

    [Fact]
    public async Task Show_ReadsAFileAtARevision_OrNothing()
    {
        repositories.Write("src/Tool/package.json", "changed\n");

        (await git.ShowAsync(first, "src/Tool/package.json", Ct)).Should().Be("{}\n");
        (await git.ShowAsync(repositories.Head0, "feature.txt", Ct)).Should().Be("feature\n");
        (await git.ShowAsync(first, "src/Tool/missing.json", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Show_OfACommitGitDoesNotHave_ThrowsNamingWhatGitSaid()
        => (await FluentActions.Awaiting(() => git.ShowAsync("0000000000000000000000000000000000000001", "feature.txt", Ct))
                .Should().ThrowAsync<GitException>())
            .Which.Message.Should().StartWith("git ls-tree failed: fatal: ").And.NotEndWith("\n");

    private Task<string> WorkingAsync(params string[] appended) => git.WorkingFingerprintAsync(["src/Tool"], appended, Ct);

    [Fact]
    public async Task TheWorkingFingerprint_ChangesWithAFilesTextPathOrTheAppendedLines()
    {
        var before = await WorkingAsync();

        (await WorkingAsync()).Should().Be(before).And.MatchRegex("^[0-9a-f]{16}$");
        (await WorkingAsync("App.cs")).Should().NotBe(before);
        repositories.Write("src/Tool/src/a.ts", "export const a = 3;\n");
        var edited = await WorkingAsync();
        edited.Should().NotBe(before);
        File.Move(InWorktree("src/Tool/src/a.ts"), InWorktree("src/Tool/src/b.ts"));
        (await WorkingAsync()).Should().NotBe(edited).And.NotBe(before);
    }

    [Fact]
    public async Task TheWorkingFingerprint_IgnoresWhatGitIgnoresAndOtherPaths()
    {
        var before = await WorkingAsync();

        repositories.Write("src/Tool/reports/out.json", "{}");
        repositories.Write("README.md", "other\n");

        (await WorkingAsync()).Should().Be(before);
    }

    [Fact]
    public async Task TheWorkingFingerprint_StaysWhenTheChangesAreCommitted()
    {
        repositories.Write("src/Tool/src/z.ts", "export const z = 1;\n");
        repositories.Write("src/Tool/src/a.ts", "export const a = 3;\n");
        var before = await WorkingAsync();

        await repositories.CommitAllAsync("third");

        (await WorkingAsync()).Should().Be(before);
    }

    [Fact]
    public async Task AWorkingFile_IsItsTextUnderTheTopLevel()
    {
        repositories.Write("src/Tool/package.json", "changed\n");

        (await git.WorkingTextAsync("src/Tool/package.json", Ct)).Should().Be("changed\n");
        (await git.WorkingTextAsync("src/Tool/missing.json", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task List_ListsTheFilesUnderADirectory()
    {
        repositories.Write("docs/adr/deep/b.md", "b");
        repositories.Write("docs/adr/0001-a.md", "a");
        await repositories.CommitAllAsync("adrs");

        (await git.ListAsync("HEAD", "docs/adr", Ct)).Should().Equal("docs/adr/0001-a.md", "docs/adr/deep/b.md");
    }

    [Fact]
    public async Task List_ListsEveryFileUnderTheTopLevel()
        => (await git.ListAsync("HEAD", ".", Ct)).Should().Contain(["README.md", "feature.txt", "src/Tool/src/a.ts"])
            .And.NotContain(path => path.StartsWith("./", StringComparison.Ordinal));

    [Fact]
    public async Task List_FailsOnAnUnknownRevision()
        => await FluentActions.Awaiting(() => git.ListAsync("nowhere", "docs", Ct))
            .Should().ThrowAsync<GitException>().WithMessage("git ls-tree failed: *");

    [Fact]
    public async Task TheTrackedFiles_AreUnderThePath()
    {
        repositories.Write("src/Tool/src/new.ts", "new\n");

        (await git.TrackedAsync(["src/Tool/src"], Ct)).Should().Equal("src/Tool/src/a.ts");
    }

    [Fact]
    public async Task TheFingerprint_IsTheHashOfTheTreeEntriesThenTheLinesAsGitHashesThem()
    {
        var paths = new[] { "src/Tool/tool.json", "src/Tool/package.json" };
        var script = await runner.RunAsync(
            "sh", ["-c", "{ git ls-tree HEAD -- \"$@\"; printf 'vitest@5.1.2\\njsdom@31.1.0\\n'; } | git hash-object --stdin", "sh", .. paths],
            repositories.Worktree,
            CancellationToken.None);

        (await git.FingerprintAsync("HEAD", paths, ["vitest@5.1.2", "jsdom@31.1.0"], Ct))
            .Should().Be(script.StandardOutput.TrimEnd()).And.HaveLength(40);
    }

    [Fact]
    public async Task TheFingerprint_ChangesWithTheTreeEntriesOnly()
    {
        string[] paths = ["src/Tool/package.json"];
        (await git.FingerprintAsync(first, paths, [], Ct)).Should().Be(await git.FingerprintAsync(second, paths, [], Ct));

        repositories.Write("src/Tool/package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        var third = await repositories.CommitAllAsync("third");

        (await git.FingerprintAsync(third, paths, [], Ct)).Should().NotBe(await git.FingerprintAsync(second, paths, [], Ct));
    }

    [Fact]
    public async Task AFingerprintOfAnUnknownCommit_Fails()
        => await FluentActions.Awaiting(() => git.FingerprintAsync("0123456789abcdef0123456789abcdef01234567", ["src/Tool"], [], Ct))
            .Should().ThrowAsync<GitException>().WithMessage("git ls-tree failed: fatal: *");

    [Fact]
    public async Task TwoFiles_AreDiffedWithoutContextAndCarriageReturnsIgnored()
    {
        repositories.Write("before", "one\ntwo\nthree\n");
        repositories.Write("after", "one\r\nTWO\r\nthree\r\n");

        var diff = await git.DiffFilesAsync(InWorktree("before"), InWorktree("after"), Ct);

        ChangedLines.Of(diff).Should().Equal(new LineRange(2, 2));
        diff.Should().NotContain("\u001b");
        diff.Split('\n').Should().NotContain(line => line.StartsWith(' '));
        (await git.DiffFilesAsync(InWorktree("before"), InWorktree("before"), Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task ADiffGitRefuses_Fails()
    {
        var refusing = Substitute.For<IProcessRunner>();
        refusing.RunAsync("git", Arg.Is<IReadOnlyList<string>>(args => args[2] == "rev-parse"), "/somewhere", Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "/repo\n", ""));
        refusing.RunAsync("git", Arg.Is<IReadOnlyList<string>>(args => args[2] == "diff"), "/repo", Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(129, "", "usage: git diff\n"));

        await FluentActions.Awaiting(() => new GitCli(refusing, "/somewhere", TextWriter.Null).DiffFilesAsync("/a", "/b", Ct))
            .Should().ThrowAsync<GitException>().WithMessage("cannot diff /b: usage: git diff");
    }
}
