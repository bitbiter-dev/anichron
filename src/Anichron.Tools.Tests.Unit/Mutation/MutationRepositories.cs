using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary>
/// A repository committed on <c>base</c> and checked out on <c>work</c>: the mutation targets App, Other and Third,
/// App's test project, and Lib, which opts out. Runs <see cref="MutationChanged"/> in it, with the scripts it starts
/// faked and git real.
/// </summary>
internal sealed class MutationRepositories : IProcessRunner, IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("mutation-changed-");
    private readonly BoundedRunner git = new();

    private MutationRepositories()
    {
    }

    /// <summary>The repository's top level, as git names it.</summary>
    public string Root { get; private set; } = "";

    public string Src => Path.Combine(Root, "src");

    public string Scripts => Path.Combine(Root, "scripts");

    /// <summary>What <c>scripts/mutation-targets.sh</c> prints.</summary>
    public string Targets { get; set; } = "App/App.csproj\nOther/Other.csproj\nThird/Third.csproj\n";

    /// <summary>What <c>scripts/mutation-targets.sh</c> exits with.</summary>
    public int TargetsExitCode { get; set; }

    /// <summary>What the unit tests exit with.</summary>
    public int TestsExitCode { get; set; }

    /// <summary>What a Stryker run exits with, by project; 0 for any other.</summary>
    public Dictionary<string, int> StrykerExitCodes { get; } = [];

    /// <summary>Thrown by every Stryker run.</summary>
    public Exception? AttachedFailure { get; set; }

    public List<AttachedRun> Attached { get; } = [];

    public int TargetListings { get; private set; }

    public static async Task<MutationRepositories> CreateAsync()
    {
        var repositories = new MutationRepositories();
        await repositories.SetUpAsync();
        return repositories;
    }

    public void Dispose() => directory.Delete(recursive: true);

    public async Task<Outcome> RunAsync(params string[] arguments)
    {
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var code = await new MutationChanged(this, Src, output, error).RunAsync(arguments, TestContext.Current.CancellationToken);
        return new Outcome(code, output.ToString(), error.ToString());
    }

    /// <summary>Runs with <c>--base base --print</c> before <paramref name="arguments"/>.</summary>
    /// <param name="arguments">The rest.</param>
    public Task<Outcome> PrintAsync(params string[] arguments) => RunAsync(["--base", "base", "--print", .. arguments]);

    /// <summary>CI's plan, with <c>--base base</c>.</summary>
    /// <param name="arguments">The rest.</param>
    public Task<Outcome> PlanAsync(params string[] arguments) => RunAsync(["--base", "base", "--matrix", .. arguments]);

    public Task WriteAsync(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return File.WriteAllTextAsync(file, content);
    }

    public async Task<string> GitAsync(params string[] arguments)
    {
        var result = await git.RunAsync("git", arguments, Root, CancellationToken.None);
        return result.ExitCode == 0
            ? result.StandardOutput.TrimEnd()
            : throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {result.StandardError}");
    }

    public async Task CommitAsync()
    {
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "change");
    }

    /// <summary>Writes <c>src/Directory.Packages.props</c>: Alpha at <paramref name="alpha"/>, Beta with <paramref name="beta"/>.</summary>
    /// <param name="alpha">Alpha's version.</param>
    /// <param name="beta">Beta's attributes.</param>
    public Task PackagesAsync(string alpha, string beta)
        => WriteAsync(
            "src/Directory.Packages.props",
            $"<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Alpha\" Version=\"{alpha}\" />\n    <PackageVersion Include=\"Beta\" {beta} />\n  </ItemGroup>\n</Project>\n");

    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
    {
        if (fileName != Path.Combine(Scripts, "mutation-targets.sh"))
            return git.RunAsync(fileName, arguments, workingDirectory, ct);
        TargetListings++;
        arguments.Should().Equal(Src);
        return Task.FromResult(new ProcessResult(TargetsExitCode, Targets, TargetsExitCode == 0 ? "" : "cannot evaluate\n"));
    }

    public Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
    {
        var temporary = environment.GetValueOrDefault("TMPDIR");
        Attached.Add(new AttachedRun(fileName, arguments, workingDirectory, temporary, temporary is not null && Directory.Exists(temporary)));
        if (arguments.Count > 1 && arguments[1] == "dotnet")
            return Task.FromResult(TestsExitCode);
        if (AttachedFailure is { } failure)
            throw failure;
        var project = arguments[arguments.ToList().IndexOf("--project") + 1];
        return Task.FromResult(StrykerExitCodes.GetValueOrDefault(project));
    }

    private static string StrykerConfig()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "src", "stryker-config.json")))
            directory = directory.Parent!;
        return File.ReadAllText(Path.Combine(directory.FullName, "src", "stryker-config.json"));
    }

    private Task ProjectAsync(string name, string properties)
        => WriteAsync($"src/{name}/{name}.csproj", $"<Project>\n  <PropertyGroup>{properties}</PropertyGroup>\n</Project>\n");

    private async Task SetUpAsync()
    {
        await git.RunAsync("git", ["init", "-q", "-b", "base"], directory.FullName, CancellationToken.None);
        Root = (await git.RunAsync("git", ["rev-parse", "--show-toplevel"], directory.FullName, CancellationToken.None)).StandardOutput.TrimEnd();
        await GitAsync("config", "user.name", "mira");
        await GitAsync("config", "user.email", "mira@example.org");
        await GitAsync("config", "commit.gpgsign", "false");

        await ProjectAsync("App", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("Other", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("Third", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("App.Tests.Unit", "<IsTestCodeProject>True</IsTestCodeProject>");
        await ProjectAsync("Lib", "<IsMutationTarget>false</IsMutationTarget>");
        await WriteAsync(
            "src/Anichron.slnx",
            "<Solution>\n" + string.Concat(((string[])["App", "Other", "Third", "App.Tests.Unit", "Lib"])
                .Select(name => $"  <Project Path=\"{name}/{name}.csproj\" />\n")) + "</Solution>\n");
        using (var real = System.Text.Json.JsonDocument.Parse(StrykerConfig()))
        {
            var since = real.RootElement.GetProperty("stryker-config").GetProperty("since").GetRawText();
            await WriteAsync(
                "src/stryker-config.json",
                $"{{\"stryker-config\": {{\"mutate\": [\"!**/Migrations/**\", \"!**/App/Program.cs\"], \"since\": {since}}}}}\n");
        }

        await WriteAsync("src/Other/Gadget.cs", "class Gadget {}\n");
        await PackagesAsync("1.0.0", "Version=\"2.0.0\"");
        await WriteAsync("src/Other.Tests.Unit/Other.Tests.Unit.csproj", "<Project />\n");
        await WriteAsync("src/Third.Tests.Unit/Third.Tests.Unit.csproj", "<Project />\n");
        await WriteAsync("src/Lib/Kit.cs", "class Kit {}\n");
        await WriteAsync("src/App/Foo.cs", "class Foo {}\n");
        await WriteAsync("src/App/Sub/Bar.cs", "class Bar {}\n");
        await WriteAsync("src/App.Tests.Unit/FooTests.cs", "class FooTests {}\n");
        await WriteAsync("src/App.Tests.Unit/OrphanTests.cs", "class OrphanTests {}\n");
        await WriteAsync("src/App.Tests.Unit/Helper.cs", "class Helper {}\n");
        await WriteAsync("src/App.Tests.Unit/FooHttpTests.cs", "class FooHttpTests {}\n");
        await WriteAsync("src/App.Tests.Unit/EfStoreTests.cs", "class EfStoreTests {}\n");
        await WriteAsync("src/App/Store.cs", "interface IStore {}\nsealed class EfStore : IStore {}\n");
        await WriteAsync("src/Rules.Tests.Unit/RulesTests.cs", "class RulesTests {}\n");
        await WriteAsync("docs/notes.md", "notes\n");
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "base");
        await GitAsync("checkout", "-q", "-b", "work");
    }
}

/// <summary>What a run exited with and printed.</summary>
/// <param name="ExitCode">Its exit code.</param>
/// <param name="Output">Its stdout.</param>
/// <param name="Error">Its stderr.</param>
internal sealed record Outcome(int ExitCode, string Output, string Error)
{
    public IReadOnlyList<string> Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
}

/// <summary>One run on the console: a script, its arguments, where it ran, and its <c>TMPDIR</c>.</summary>
/// <param name="FileName">The program.</param>
/// <param name="Arguments">Its arguments.</param>
/// <param name="WorkingDirectory">Where it ran.</param>
/// <param name="Temporary">Its <c>TMPDIR</c>, if set.</param>
/// <param name="TemporaryExisted">Whether that directory existed when it started.</param>
internal sealed record AttachedRun(
    string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory, string? Temporary, bool TemporaryExisted);
