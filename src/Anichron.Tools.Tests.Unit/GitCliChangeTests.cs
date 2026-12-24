using Anichron.Testing.Files;
using Anichron.Tools.Dod;
using Anichron.Tools.Mutation;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary>
/// <see cref="GitCli"/>'s calls on what changed: since a commit, uncommitted, between commits. <c>first</c> and
/// <c>second</c> hold the UI's files; <c>mergeBase</c> then adds <c>src/App</c>'s.
/// </summary>
public sealed class GitCliChangeTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BoundedRunner runner = new();
    private GitRepositories repositories = null!;
    private GitCli git = null!;
    private GitCli fromApp = null!;
    private string first = "";
    private string second = "";
    private string mergeBase = "";

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        (first, second) = await repositories.CommitTwiceAsync();
        repositories.Write("src/App/Foo.cs", "class Foo {}");
        repositories.Write("src/App/Bar.cs", "class Bar {}");
        repositories.Write("src/App/Gone.cs", "class Gone {}");
        repositories.Write("src/App/Moved.cs", "class Moved {}");
        repositories.Write("src/App/notes.md", "notes");
        mergeBase = await repositories.CommitAllAsync("base");
        git = new GitCli(runner, Path.Combine(repositories.Worktree, "src"), TextWriter.Null);
        fromApp = new GitCli(runner, Path.Combine(repositories.Worktree, "src", "App"), TextWriter.Null);
    }

    public ValueTask DisposeAsync()
    {
        repositories.Dispose();
        return ValueTask.CompletedTask;
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    [Fact]
    public async Task Changed_ListsCommittedStagedUnstagedAndUntrackedChanges_InOrder()
    {
        repositories.Write("src/App/Foo.cs", "class Foo { int x; }");
        await GitAsync("commit", "-qam", "work");
        repositories.Write("src/App/Bar.cs", "class Bar { int y; }");
        await GitAsync("add", "src/App/Bar.cs");
        repositories.Write("src/App/notes.md", "more");
        repositories.Write("src/App/Baz.cs", "class Baz {}");
        repositories.Write("src/Ünïcode +'s.cs", "class U {}");

        (await fromApp.ChangedAsync(mergeBase, ["src"], deleted: true, Ct)).Should().Equal(
            "src/App/Bar.cs", "src/App/Baz.cs", "src/App/Foo.cs", "src/App/notes.md", "src/Ünïcode +'s.cs");
    }

    [Theory]
    [InlineData(true, new[] { "src/App/Gone.cs", "src/App/Moved.cs", "src/Other/Moved.cs" })]
    [InlineData(false, new[] { "src/Other/Moved.cs" })]
    public async Task Changed_CountsADeletedPathOnlyWhenAsked_AndAMoveAsBothItsPaths(bool deleted, string[] expected)
    {
        await GitAsync("rm", "-q", "src/App/Gone.cs");
        Directory.CreateDirectory(Path.Combine(repositories.Worktree, "src", "Other"));
        await GitAsync("mv", "src/App/Moved.cs", "src/Other/Moved.cs");
        await GitAsync("commit", "-qm", "work");

        (await fromApp.ChangedAsync(mergeBase, ["src"], deleted, Ct)).Should().Equal(expected);
    }

    [Fact]
    public async Task Changed_ReadsPathspecsFromTheTopLevel_ExclusionsIncluded()
    {
        repositories.Write("src/App/Foo.cs", "class Foo { int x; }");
        repositories.Write("src/App/Fixtures/New.cs", "class New {}");
        repositories.Write("src/App/notes.md", "more");
        repositories.Write("docs/Elsewhere.cs", "class Elsewhere {}");

        (await fromApp.ChangedAsync(mergeBase, ["src/*.cs", ":(exclude,glob)src/**/Fixtures/**"], deleted: false, Ct))
            .Should().Equal("src/App/Foo.cs");
    }

    [Theory]
    [InlineData(":(literal)src/App/Foo.cs", new[] { "src/App/Foo.cs" })]
    [InlineData(":(literal)src/App/[F]oo.cs", new[] { "src/App/[F]oo.cs" })]
    [InlineData(":(literal)src/App/*.cs", new string[0])]
    [InlineData(":(glob)src/App/*.cs", new[] { "src/App/Foo.cs", "src/App/[F]oo.cs" })]
    [InlineData(":(glob)src/App/*/New.cs", new[] { "src/App/Sub/New.cs" })]
    [InlineData(":(glob)src/App/**/*.cs", new[] { "src/App/Foo.cs", "src/App/Sub/Deep/New.cs", "src/App/Sub/New.cs", "src/App/[F]oo.cs" })]
    public async Task Changed_TakesALiteralPathAsWritten_AndAGlobsStarWithinOneFolder(string pathspec, string[] expected)
    {
        repositories.Write("src/App/Foo.cs", "class Foo { int x; }");
        repositories.Write("src/App/[F]oo.cs", "class Bracketed {}");
        repositories.Write("src/App/Sub/New.cs", "class New {}");
        repositories.Write("src/App/Sub/Deep/New.cs", "class New {}");

        (await fromApp.ChangedAsync(mergeBase, [pathspec], deleted: true, Ct)).Should().Equal(expected);
    }

    [Fact]
    public async Task Changed_LeavesOutWhatTheRealConfigSaysNoStrykerRunReads()
    {
        string[] unread =
        [
            "src/Anichron.Tests.Integration/Video/VideoTests.cs",
            "src/Anichron.Tests.Integration/Video/Fixtures/clip.mov",
            "src/App.Tests.Unit/Fixtures/photo.jpg",
            "src/Anichron.Architecture.Tests.Unit/Helper.cs",
            "src/Anichron.Architecture.Tests.Unit/architecture-exceptions.json",
            "src/docker-compose.yml",
            "src/docker-compose.device.yml",
            "src/docker-compose.device.env",
            "src/.env.example",
            "src/.dockerignore",
            "src/Anichron.Worker/Dockerfile",
            "src/coverlet.mtp.appsettings.json",
            "src/Anichron.API/Anichron.API.http",
            "src/Anichron.UI/src/a.ts",
        ];
        foreach (var path in unread)
            repositories.Write(path, "x");
        var setup = MutationSetup.Read(Path.GetDirectoryName(RepositoryFile.Find("src/stryker-config.json"))!);

        (await fromApp.ChangedAsync(mergeBase, ["src", .. setup.Unread], deleted: true, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task Changed_WhenGitFails_IsRefused()
    {
        var act = () => git.ChangedAsync("no-such-commit", ["src"], deleted: true, Ct);

        (await act.Should().ThrowAsync<GitException>())
            .Which.Should().Match<GitException>(stop => stop.ExitCode == 1 && stop.Message.StartsWith("git diff failed: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Changed_AreCommittedStagedUnstagedDeletedAndUntrackedUnderThePaths_IgnoredLeftOut()
    {
        repositories.Write("src/Tool/src/staged.ts", "staged\n");
        await GitAsync("add", "src/Tool/src/staged.ts");
        repositories.Write("src/Tool/package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        File.Delete(Path.Combine(repositories.Worktree, "README.md"));
        repositories.Write("src/Tool/src/new.ts", "new\n");
        repositories.Write("src/Tool/reports/ignored.json", "{}\n");

        (await git.ChangedAsync(first, ["src/Tool"], deleted: true, Ct)).Should().Equal(
            "src/Tool/package.json",
            "src/Tool/src/a.ts",
            "src/Tool/src/new.ts",
            "src/Tool/src/staged.ts");
        (await git.ChangedAsync(second, ["README.md", "src/Tool/src/new.ts"], deleted: true, Ct)).Should().Equal(
            "README.md", "src/Tool/src/new.ts");
        (await git.ChangedAsync(second, ["src/Tool/tool.json"], deleted: true, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task AFileChangedAndUntrackedOnce_IsListedOnce()
    {
        await GitAsync("rm", "-q", "--cached", "src/Tool/src/a.ts");

        (await git.ChangedAsync(second, ["src/Tool"], deleted: true, Ct)).Should().Equal("src/Tool/src/a.ts");
    }

    [Fact]
    public async Task IsDirty_ForACommittedWorktree_IsFalse() => (await git.IsDirtyAsync([], Ct)).Should().BeFalse();

    [Fact]
    public async Task IsDirty_WithAnUntrackedFile_IsTrue()
    {
        repositories.Write("new.txt", "new");

        (await git.IsDirtyAsync([], Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task IsDirty_LooksOnlyAtThePaths()
    {
        string[] paths = ["src/Tool/vite.config.ts"];
        repositories.Write("new.txt", "new");
        (await git.IsDirtyAsync(paths, Ct)).Should().BeFalse();

        repositories.Write("src/Tool/vite.config.ts", "export {};\n");

        (await git.IsDirtyAsync(paths, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task Differences_AreByPathAndAnErrorCountsAsOne()
    {
        (await git.DiffersAsync(first, "HEAD", ["src/Tool"], Ct)).Should().BeTrue();
        (await git.DiffersAsync(first, "HEAD", ["src/Tool/tool.json"], Ct)).Should().BeFalse();
        (await git.DiffersAsync("missing", "HEAD", ["src/Tool/tool.json"], Ct)).Should().BeTrue();
    }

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
            .Should().ThrowAsync<GitException>().WithMessage("git diff failed: *");
}
