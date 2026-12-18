using Anichron.Testing.Files;
using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationGitCliTests : IAsyncLifetime
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("mutation-git-");
    private readonly CountingRunner runner = new();
    private string root = "";
    private string mergeBase = "";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await GitInAsync(directory.FullName, "init", "-q", "-b", "base");
        root = await GitInAsync(directory.FullName, "rev-parse", "--show-toplevel");
        await GitAsync("config", "user.name", "mira");
        await GitAsync("config", "user.email", "mira@example.org");
        await GitAsync("config", "commit.gpgsign", "false");
        await WriteAsync("src/App/Foo.cs", "class Foo {}");
        await WriteAsync("src/App/Bar.cs", "class Bar {}");
        await WriteAsync("src/App/Gone.cs", "class Gone {}");
        await WriteAsync("src/App/Moved.cs", "class Moved {}");
        await WriteAsync("src/App/notes.md", "notes");
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "base");
        mergeBase = await GitAsync("rev-parse", "HEAD");
        await GitAsync("checkout", "-q", "-b", "work");
    }

    public ValueTask DisposeAsync()
    {
        directory.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    private MutationGitCli Cli(string? from = null) => new(runner, from ?? Path.Combine(root, "src", "App"));

    private static async Task<string> GitInAsync(string where, params string[] arguments)
    {
        var result = await new BoundedRunner().RunAsync("git", arguments, where, CancellationToken.None);
        return result.ExitCode == 0
            ? result.StandardOutput.TrimEnd()
            : throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {result.StandardError}");
    }

    private Task<string> GitAsync(params string[] arguments) => GitInAsync(root, arguments);

    private Task WriteAsync(string path, string content)
    {
        var file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return File.WriteAllTextAsync(file, content, Ct);
    }

    [Fact]
    public async Task TopLevel_IsTheRepositorysFromAnyFolderInIt_AskedOnce()
    {
        var cli = Cli();

        (await cli.TopLevelAsync(Ct)).Should().Be(root);
        (await cli.TopLevelAsync(Ct)).Should().Be(root);
        await cli.MergeBaseAsync("base", Ct);

        runner.Calls.Count(call => call.Contains("--show-toplevel")).Should().Be(1);
    }

    [Fact]
    public async Task TopLevel_OutsideARepository_IsRefused()
    {
        var elsewhere = Directory.CreateTempSubdirectory("not-a-repository-");
        try
        {
            var act = () => Cli(elsewhere.FullName).TopLevelAsync(Ct);

            (await act.Should().ThrowAsync<MutationStopException>())
                .Which.Should().Match<MutationStopException>(stop =>
                    stop.ExitCode == 2 && stop.Message == $"not in a git repository: {elsewhere.FullName}");
        }
        finally
        {
            elsewhere.Delete();
        }
    }

    [Fact]
    public async Task MergeBase_OfAKnownRef_IsItsCommit()
    {
        await WriteAsync("src/App/Foo.cs", "class Foo { int x; }");
        await GitAsync("commit", "-qam", "work");

        (await Cli().MergeBaseAsync("base", Ct)).Should().Be(mergeBase);
    }

    [Fact]
    public async Task MergeBase_OfAnUnknownRef_IsNull()
        => (await Cli().MergeBaseAsync("no-such-ref", Ct)).Should().BeNull();

    [Fact]
    public async Task Changed_ListsCommittedStagedUnstagedAndUntrackedChanges_InOrder()
    {
        await WriteAsync("src/App/Foo.cs", "class Foo { int x; }");
        await GitAsync("commit", "-qam", "work");
        await WriteAsync("src/App/Bar.cs", "class Bar { int y; }");
        await GitAsync("add", "src/App/Bar.cs");
        await WriteAsync("src/App/notes.md", "more");
        await WriteAsync("src/App/Baz.cs", "class Baz {}");
        await WriteAsync("src/Ünïcode +'s.cs", "class U {}");

        (await Cli().ChangedAsync(mergeBase, ["src"], deleted: true, Ct)).Should().Equal(
            "src/App/Bar.cs", "src/App/Baz.cs", "src/App/Foo.cs", "src/App/notes.md", "src/Ünïcode +'s.cs");
    }

    [Theory]
    [InlineData(true, new[] { "src/App/Gone.cs", "src/App/Moved.cs", "src/Other/Moved.cs" })]
    [InlineData(false, new[] { "src/Other/Moved.cs" })]
    public async Task Changed_CountsADeletedPathOnlyWhenAsked_AndAMoveAsBothItsPaths(bool deleted, string[] expected)
    {
        await GitAsync("rm", "-q", "src/App/Gone.cs");
        Directory.CreateDirectory(Path.Combine(root, "src", "Other"));
        await GitAsync("mv", "src/App/Moved.cs", "src/Other/Moved.cs");
        await GitAsync("commit", "-qm", "work");

        (await Cli().ChangedAsync(mergeBase, ["src"], deleted, Ct)).Should().Equal(expected);
    }

    [Fact]
    public async Task Changed_ReadsPathspecsFromTheTopLevel_ExclusionsIncluded()
    {
        await WriteAsync("src/App/Foo.cs", "class Foo { int x; }");
        await WriteAsync("src/App/Fixtures/New.cs", "class New {}");
        await WriteAsync("src/App/notes.md", "more");
        await WriteAsync("docs/Elsewhere.cs", "class Elsewhere {}");

        (await Cli().ChangedAsync(mergeBase, ["src/*.cs", ":(exclude,glob)src/**/Fixtures/**"], deleted: false, Ct))
            .Should().Equal("src/App/Foo.cs");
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
            await WriteAsync(path, "x");
        var setup = MutationSetup.Read(Path.GetDirectoryName(RepositoryFile.Find("src/stryker-config.json"))!);

        (await Cli().ChangedAsync(mergeBase, ["src", .. setup.Unread], deleted: true, Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task Changed_WhenGitFails_IsRefused()
    {
        var act = () => Cli().ChangedAsync("no-such-commit", ["src"], deleted: true, Ct);

        (await act.Should().ThrowAsync<MutationStopException>())
            .Which.Should().Match<MutationStopException>(stop => stop.ExitCode == 2 && stop.Message.StartsWith("git diff failed: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Show_GivesAFileAtACommit()
    {
        await WriteAsync("src/App/Foo.cs", "class Foo { int x; }");

        (await Cli().ShowAsync(mergeBase, "src/App/Foo.cs", Ct)).Should().Be("class Foo {}");
    }

    [Fact]
    public async Task Show_OfAFileTheCommitLacks_IsNull()
        => (await Cli().ShowAsync(mergeBase, "src/App/Baz.cs", Ct)).Should().BeNull();

    private sealed class CountingRunner : IProcessRunner
    {
        private readonly BoundedRunner runner = new();

        public List<string> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        {
            Calls.Add(string.Join(' ', arguments));
            return runner.RunAsync(fileName, arguments, workingDirectory, ct);
        }

        public Task<ProcessResult> RunAsync(
            string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<int> StreamAsync(
            string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<int> RunAttachedAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            CancellationToken ct)
            => throw new NotSupportedException();
    }
}
