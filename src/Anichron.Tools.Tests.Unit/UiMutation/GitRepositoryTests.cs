using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>A real repository: <c>first</c> commits the UI's setup and a logic file, <c>second</c> changes the logic file.</summary>
public sealed class GitRepositoryTests : IAsyncLifetime
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("git-repository-");
    private readonly BoundedRunner runner = new();
    private GitRepository repository = null!;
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
        repository = new GitRepository(runner, Path.Combine(Repo, "src"));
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
        => (await repository.RootAsync()).Should().Be(await GitAsync("rev-parse", "--show-toplevel"));

    [Fact]
    public async Task TheRoot_IsAskedOnce()
    {
        var counted = Substitute.For<IProcessRunner>();
        counted.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "/repo\n", ""));
        var counting = new GitRepository(counted, "/somewhere");

        await counting.RootAsync();
        (await counting.RootAsync()).Should().Be("/repo");

        await counted.Received(1).RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheMergeBase_IsTheRefsWithHead()
    {
        await GitAsync("branch", "old", first);

        (await repository.MergeBaseAsync("old")).Should().Be(first);
        (await repository.MergeBaseAsync("missing")).Should().BeNull();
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

        (await repository.ChangedSinceAsync(first, ["src/Anichron.UI"])).Should().Equal(
            "src/Anichron.UI/package.json",
            "src/Anichron.UI/src/a.ts",
            "src/Anichron.UI/src/new.ts",
            "src/Anichron.UI/src/staged.ts");
        (await repository.ChangedSinceAsync(second, ["README.md", "src/Anichron.UI/src/new.ts"])).Should().Equal(
            "README.md", "src/Anichron.UI/src/new.ts");
        (await repository.ChangedSinceAsync(second, ["src/Anichron.UI/stryker.config.json"])).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileChangedAndUntrackedOnce_IsListedOnce()
    {
        await GitAsync("rm", "-q", "--cached", "src/Anichron.UI/src/a.ts");

        (await repository.ChangedSinceAsync(second, ["src/Anichron.UI"])).Should().Equal("src/Anichron.UI/src/a.ts");
    }

    [Fact]
    public async Task ACommitThisCheckoutHas_IsKnown()
    {
        (await repository.HasCommitAsync(first)).Should().BeTrue();
        (await repository.HasCommitAsync("0123456789abcdef0123456789abcdef01234567")).Should().BeFalse();
        (await repository.HasCommitAsync(await GitAsync("rev-parse", "HEAD^{tree}"))).Should().BeFalse();
    }

    [Fact]
    public async Task TheFingerprint_IsTheHashOfTheSetupsTreeEntriesAsGitHashesThem()
    {
        var paths = new[] { "src/Anichron.UI/stryker.config.json", "src/Anichron.UI/package.json" };
        var script = await runner.RunAsync(
            "sh", ["-c", "git ls-tree HEAD -- \"$@\" | git hash-object --stdin", "sh", .. paths], Repo, CancellationToken.None);

        (await repository.FingerprintAsync("HEAD", paths)).Should().Be(script.StandardOutput.TrimEnd()).And.HaveLength(40);
    }

    [Fact]
    public async Task TheFingerprint_ChangesWithTheSetupOnly()
    {
        var setup = UiPaths.Setup;
        (await repository.FingerprintAsync(first, setup)).Should().Be(await repository.FingerprintAsync(second, setup));

        Write("src/Anichron.UI/package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        var third = await CommitAsync("third");

        (await repository.FingerprintAsync(third, setup)).Should().NotBe(await repository.FingerprintAsync(second, setup));
    }

    [Theory]
    [InlineData("src/Anichron.UI/stryker.config.json")]
    [InlineData("src/Anichron.UI/vite.config.ts")]
    [InlineData("src/Anichron.UI/package.json")]
    [InlineData("src/Anichron.UI/pnpm-lock.yaml")]
    public async Task TheFingerprint_ChangesWithEachSetupFile(string path)
    {
        var before = await repository.FingerprintAsync("HEAD", UiPaths.Setup);
        Write(path, "changed\n");
        await CommitAsync("third");

        (await repository.FingerprintAsync("HEAD", UiPaths.Setup)).Should().NotBe(before);
    }

    [Fact]
    public async Task AFingerprintOfAnUnknownCommit_Fails()
        => await FluentActions.Awaiting(() => repository.FingerprintAsync("0123456789abcdef0123456789abcdef01234567", UiPaths.Setup))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("git ls-tree 0123456789abcdef0123456789abcdef01234567 -- *");

    [Fact]
    public async Task AnUncommittedSetup_IsDirty()
    {
        (await repository.IsDirtyAsync(UiPaths.Setup)).Should().BeFalse();

        Write("src/Anichron.UI/vite.config.ts", "export {};\n");

        (await repository.IsDirtyAsync(UiPaths.Setup)).Should().BeTrue();
    }

    [Fact]
    public async Task HeadAndItsTree_AreRead()
    {
        IRepository read = repository;

        (await read.HeadAsync()).Should().Be(second);
        (await read.HeadTreeAsync()).Should().Be(await GitAsync("rev-parse", "HEAD^{tree}"));
    }

    [Fact]
    public async Task AParent_IsThereFromTheSecondCommit()
    {
        IRepository read = repository;
        (await read.HasParentAsync()).Should().BeTrue();

        await GitAsync("checkout", "-q", first);

        (await read.HasParentAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task AncestryAndDepth_AreHeadsHistory()
    {
        await GitAsync("checkout", "-q", first);

        (await repository.IsAncestorOfHeadAsync(first)).Should().BeTrue();
        (await repository.IsAncestorOfHeadAsync(second)).Should().BeFalse();
        (await repository.DepthAsync(first)).Should().Be(1);
        (await repository.DepthAsync(second)).Should().Be(2);
    }

    [Fact]
    public async Task Differences_AreByPathAndAnErrorCountsAsOne()
    {
        (await repository.DiffersAsync(first, "HEAD", ["src/Anichron.UI"])).Should().BeTrue();
        (await repository.DiffersAsync(first, "HEAD", UiPaths.Setup)).Should().BeFalse();
        (await repository.DiffersAsync("missing", "HEAD", UiPaths.Setup)).Should().BeTrue();
    }

    [Fact]
    public async Task TheTrackedFiles_AreUnderThePath()
    {
        Write("src/Anichron.UI/src/new.ts", "new\n");

        IRepository read = repository;
        (await read.TrackedAsync("src/Anichron.UI/src")).Should().Equal("src/Anichron.UI/src/a.ts");
    }

    [Fact]
    public async Task TwoFiles_AreDiffedWithoutContextAndCarriageReturnsIgnored()
    {
        Write("before", "one\ntwo\nthree\n");
        Write("after", "one\r\nTWO\r\nthree\r\n");

        var diff = await repository.DiffFilesAsync(Path.Combine(Repo, "before"), Path.Combine(Repo, "after"));

        ChangedLines.Of(diff).Should().Equal(new LineRange(2, 2));
        diff.Should().NotContain("\u001b");
        diff.Split('\n').Should().NotContain(line => line.StartsWith(' '));
        (await repository.DiffFilesAsync(Path.Combine(Repo, "before"), Path.Combine(Repo, "before"))).Should().BeEmpty();
    }

    [Fact]
    public async Task ADiffGitRefuses_Fails()
    {
        var refusing = Substitute.For<IProcessRunner>();
        refusing.RunAsync("git", Arg.Is<IReadOnlyList<string>>(args => args[0] == "rev-parse"), "/somewhere", Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "/repo\n", ""));
        refusing.RunAsync("git", Arg.Is<IReadOnlyList<string>>(args => args[0] == "diff"), "/repo", Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(129, "", "usage: git diff\n"));

        await FluentActions.Awaiting(() => new GitRepository(refusing, "/somewhere").DiffFilesAsync("/a", "/b"))
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("cannot diff /b: usage: git diff");
    }

    [Fact]
    public async Task ADirectoryOutsideACheckout_Fails()
        => await FluentActions.Awaiting(() => new GitRepository(runner, root.FullName).RootAsync())
            .Should().ThrowAsync<UiMutationStopException>().WithMessage("git rev-parse --show-toplevel: *");
}
