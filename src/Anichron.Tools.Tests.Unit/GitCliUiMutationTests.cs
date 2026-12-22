using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit;

/// <summary>A real repository: <c>first</c> commits the UI's setup and a logic file, <c>second</c> changes the logic file.</summary>
public sealed class GitCliUiMutationTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("git-repository-");
    private readonly BoundedRunner runner = new();
    private GitCli repository = null!;
    private string first = "";
    private string second = "";

    private string Repo => Path.Combine(root.FullName, "repo");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(Repo);
        await GitAsync("init", "-q", "-b", "master");
        await GitAsync("config", "user.name", "mira");
        await GitAsync("config", "user.email", "mira@example.org");
        await GitAsync("config", "commit.gpgsign", "false");
        Write("src/Anichron.UI/stryker.config.json", "{}\n");
        Write("src/Anichron.UI/package.json", "{}\n");
        Write("src/Anichron.UI/src/a.ts", "export const a = 1;\n");
        Write("src/Anichron.UI/.gitignore", "reports/\n");
        Write("README.md", "readme\n");
        first = await CommitAsync("first");
        Write("src/Anichron.UI/src/a.ts", "export const a = 2;\n");
        second = await CommitAsync("second");
        repository = new GitCli(runner, Path.Combine(Repo, "src"), TextWriter.Null);
    }

    public ValueTask DisposeAsync()
    {
        root.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    private void Write(string path, string content)
    {
        var file = Path.Combine(Repo, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private async Task<string> GitAsync(params string[] arguments)
    {
        var result = await runner.RunAsync("git", arguments, Repo, CancellationToken.None);
        result.ExitCode.Should().Be(0, result.StandardError);
        return result.StandardOutput.TrimEnd();
    }

    private async Task<string> CommitAsync(string message)
    {
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", message);
        return await GitAsync("rev-parse", "HEAD");
    }

    [Fact]
    public async Task TheRoot_IsTheTopLevelOfTheDirectoryItRunsIn()
        => (await repository.TopLevelAsync(Ct)).Should().Be(await GitAsync("rev-parse", "--show-toplevel"));

    [Fact]
    public async Task TheRoot_IsAskedOnce()
    {
        var counted = Substitute.For<IProcessRunner>();
        counted.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "/repo\n", ""));
        var counting = new GitCli(counted, "/somewhere", TextWriter.Null);

        await counting.TopLevelAsync(Ct);
        (await counting.TopLevelAsync(Ct)).Should().Be("/repo");

        await counted.Received(1).RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheMergeBase_IsTheRefsWithHead()
    {
        await GitAsync("branch", "old", first);

        (await repository.MergeBaseAsync("old", Ct)).Should().Be(first);
        (await repository.MergeBaseAsync("missing", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task TheFilesChanged_AreCommittedStagedUnstagedDeletedAndUntrackedUnderThePaths()
    {
        Write("src/Anichron.UI/src/staged.ts", "staged\n");
        await GitAsync("add", "src/Anichron.UI/src/staged.ts");
        Write("src/Anichron.UI/package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        File.Delete(Path.Combine(Repo, "README.md"));
        Write("src/Anichron.UI/src/new.ts", "new\n");
        Write("src/Anichron.UI/reports/ignored.json", "{}\n");

        (await repository.ChangedAsync(first, ["src/Anichron.UI"], deleted: true, Ct)).Should().Equal(
            "src/Anichron.UI/package.json",
            "src/Anichron.UI/src/a.ts",
            "src/Anichron.UI/src/new.ts",
            "src/Anichron.UI/src/staged.ts");
        (await repository.ChangedAsync(second, ["README.md", "src/Anichron.UI/src/new.ts"], deleted: true, Ct)).Should().Equal(
            "README.md", "src/Anichron.UI/src/new.ts");
        (await repository.ChangedAsync(second, ["src/Anichron.UI/stryker.config.json"], deleted: true, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileChangedAndUntrackedOnce_IsListedOnce()
    {
        await GitAsync("rm", "-q", "--cached", "src/Anichron.UI/src/a.ts");

        (await repository.ChangedAsync(second, ["src/Anichron.UI"], deleted: true, Ct)).Should().Equal("src/Anichron.UI/src/a.ts");
    }

    [Fact]
    public async Task ACommitThisCheckoutHas_IsKnown()
    {
        (await repository.HasCommitAsync(first, Ct)).Should().BeTrue();
        (await repository.HasCommitAsync("0123456789abcdef0123456789abcdef01234567", Ct)).Should().BeFalse();
        (await repository.HasCommitAsync(await GitAsync("rev-parse", "HEAD^{tree}"), Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task TheFingerprint_IsTheHashOfTheTreeEntriesThenTheLinesAsGitHashesThem()
    {
        var paths = new[] { "src/Anichron.UI/stryker.config.json", "src/Anichron.UI/package.json" };
        var script = await runner.RunAsync(
            "sh", ["-c", "{ git ls-tree HEAD -- \"$@\"; printf 'vitest@5.1.2\\njsdom@31.1.0\\n'; } | git hash-object --stdin", "sh", .. paths],
            Repo,
            CancellationToken.None);

        (await repository.FingerprintAsync("HEAD", paths, ["vitest@5.1.2", "jsdom@31.1.0"], Ct))
            .Should().Be(script.StandardOutput.TrimEnd()).And.HaveLength(40);
    }

    [Fact]
    public async Task TheFingerprint_ChangesWithTheTreeEntriesOnly()
    {
        string[] paths = ["src/Anichron.UI/package.json"];
        (await repository.FingerprintAsync(first, paths, [], Ct)).Should().Be(await repository.FingerprintAsync(second, paths, [], Ct));

        Write("src/Anichron.UI/package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        var third = await CommitAsync("third");

        (await repository.FingerprintAsync(third, paths, [], Ct)).Should().NotBe(await repository.FingerprintAsync(second, paths, [], Ct));
    }

    [Fact]
    public async Task AFingerprintOfAnUnknownCommit_Fails()
        => await FluentActions.Awaiting(() => repository.FingerprintAsync("0123456789abcdef0123456789abcdef01234567", ["src/Anichron.UI"], [], Ct))
            .Should().ThrowAsync<GitException>().WithMessage("git ls-tree failed: fatal: *");

    [Fact]
    public async Task AShownFile_IsItsTextInTheCommit()
    {
        Write("src/Anichron.UI/package.json", "changed\n");

        (await repository.ShowAsync(first, "src/Anichron.UI/package.json", Ct)).Should().Be("{}\n");
        (await repository.ShowAsync(first, "src/Anichron.UI/missing.json", Ct)).Should().BeNull();
        (await FluentActions.Awaiting(() => repository.ShowAsync("missing", "src/Anichron.UI/package.json", Ct)).Should().ThrowAsync<GitException>())
            .Which.Message.Should().StartWith("git ls-tree failed: fatal: ");
    }

    [Fact]
    public async Task AWorkingFile_IsItsTextUnderTheRoot()
    {
        Write("src/Anichron.UI/package.json", "changed\n");

        (await repository.WorkingTextAsync("src/Anichron.UI/package.json", Ct)).Should().Be("changed\n");
        (await repository.WorkingTextAsync("src/Anichron.UI/missing.json", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task AnUncommittedPath_IsDirty()
    {
        string[] paths = ["src/Anichron.UI/vite.config.ts"];
        (await repository.IsDirtyAsync(paths, Ct)).Should().BeFalse();

        Write("src/Anichron.UI/vite.config.ts", "export {};\n");

        (await repository.IsDirtyAsync(paths, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task HeadAndItsTree_AreRead()
    {
        IRepository read = repository;

        (await read.HeadAsync(Ct)).Should().Be(second);
        (await read.HeadTreeAsync(Ct)).Should().Be(await GitAsync("rev-parse", "HEAD^{tree}"));
    }

    [Fact]
    public async Task AParent_IsThereFromTheSecondCommit()
    {
        IRepository read = repository;
        (await read.HasParentAsync(Ct)).Should().BeTrue();

        await GitAsync("checkout", "-q", first);

        (await read.HasParentAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task AncestryAndDepth_AreHeadsHistory()
    {
        await GitAsync("checkout", "-q", first);

        (await repository.IsAncestorOfHeadAsync(first, Ct)).Should().BeTrue();
        (await repository.IsAncestorOfHeadAsync(second, Ct)).Should().BeFalse();
        (await repository.DepthAsync(first, Ct)).Should().Be(1);
        (await repository.DepthAsync(second, Ct)).Should().Be(2);
    }

    [Fact]
    public async Task Differences_AreByPathAndAnErrorCountsAsOne()
    {
        (await repository.DiffersAsync(first, "HEAD", ["src/Anichron.UI"], Ct)).Should().BeTrue();
        (await repository.DiffersAsync(first, "HEAD", ["src/Anichron.UI/stryker.config.json"], Ct)).Should().BeFalse();
        (await repository.DiffersAsync("missing", "HEAD", ["src/Anichron.UI/stryker.config.json"], Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task TheTrackedFiles_AreUnderThePath()
    {
        Write("src/Anichron.UI/src/new.ts", "new\n");

        IRepository read = repository;
        (await read.TrackedAsync("src/Anichron.UI/src", Ct)).Should().Equal("src/Anichron.UI/src/a.ts");
    }

    [Fact]
    public async Task TwoFiles_AreDiffedWithoutContextAndCarriageReturnsIgnored()
    {
        Write("before", "one\ntwo\nthree\n");
        Write("after", "one\r\nTWO\r\nthree\r\n");

        var diff = await repository.DiffFilesAsync(Path.Combine(Repo, "before"), Path.Combine(Repo, "after"), Ct);

        ChangedLines.Of(diff).Should().Equal(new LineRange(2, 2));
        diff.Should().NotContain("\u001b");
        diff.Split('\n').Should().NotContain(line => line.StartsWith(' '));
        (await repository.DiffFilesAsync(Path.Combine(Repo, "before"), Path.Combine(Repo, "before"), Ct)).Should().BeEmpty();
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

    [Fact]
    public async Task ADirectoryOutsideACheckout_Fails()
        => await FluentActions.Awaiting(() => new GitCli(runner, root.FullName, TextWriter.Null).TopLevelAsync(Ct))
            .Should().ThrowAsync<GitException>().WithMessage("git rev-parse failed: fatal: not a git repository*");
}
