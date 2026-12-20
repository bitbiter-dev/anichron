using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary>
/// The files of a repository at <c>base</c>: the mutation targets App, Other and Third, App's test project, and Lib,
/// which opts out. Runs <see cref="MutationChanged"/> in it against a <see cref="FakeMutationGit"/>, with the scripts
/// it starts faked.
/// </summary>
internal sealed class MutationWorkspace : IProcessRunner, IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("mutation-changed-");

    private MutationWorkspace() => Git = new FakeMutationGit(Root);

    public FakeMutationGit Git { get; }

    public string Root => directory.FullName;

    public string Src => Path.Combine(Root, "src");

    public string Scripts => Path.Combine(Root, "scripts");

    /// <summary>What <c>scripts/mutation-targets.sh</c> prints.</summary>
    public string Targets { get; set; } = "App/App.csproj\nOther/Other.csproj\nThird/Third.csproj\n";

    /// <summary>What <c>scripts/mutation-targets.sh</c> exits with.</summary>
    public int TargetsExitCode { get; set; }

    public int TestsExitCode { get; set; }

    /// <summary>What a Stryker run exits with, by project; 0 for any other.</summary>
    public Dictionary<string, int> StrykerExitCodes { get; } = [];

    /// <summary>Thrown by every Stryker run.</summary>
    public Exception? StrykerFailure { get; set; }

    public List<AttachedRun> Attached { get; } = [];

    /// <summary>Where the runs' temporary directories go, as <c>TMPDIR</c> would name it.</summary>
    public string TemporaryRoot { get; set; } = Path.GetTempPath();

    public int TargetListings { get; private set; }

    public static async Task<MutationWorkspace> CreateAsync()
    {
        var workspace = new MutationWorkspace();
        await workspace.SetUpAsync();
        return workspace;
    }

    public void Dispose() => directory.Delete(recursive: true);

    public async Task<Outcome> RunAsync(params string[] arguments)
    {
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var code = await Dispatched.RunAsync(
            "mutation-changed", ct => new MutationChanged(Git, this, output, error, TemporaryRoot).RunAsync(arguments, ct), error, CancellationToken.None);
        return new Outcome(code, output.ToString(), error.ToString());
    }

    /// <summary>Runs with <c>--base base --print</c> before <paramref name="arguments"/>.</summary>
    /// <param name="arguments">The rest.</param>
    public Task<Outcome> PrintAsync(params string[] arguments) => RunAsync(["--base", "base", "--print", .. arguments]);

    /// <summary>CI's plan, with <c>--base base</c>.</summary>
    /// <param name="arguments">The rest.</param>
    public Task<Outcome> PlanAsync(params string[] arguments) => RunAsync(["--base", "base", "--matrix", .. arguments]);

    /// <summary>Writes a file, unchanged since the merge-base.</summary>
    /// <param name="path">From the top level.</param>
    /// <param name="content">Its text.</param>
    public Task WriteAsync(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return File.WriteAllTextAsync(file, content);
    }

    /// <summary>Writes a file changed since the merge-base.</summary>
    /// <param name="path">From the top level.</param>
    /// <param name="content">Its text.</param>
    public Task ChangeAsync(string path, string content)
    {
        Git.Changes[path] = false;
        return WriteAsync(path, content);
    }

    /// <summary>Deletes a file since the merge-base.</summary>
    /// <param name="path">From the top level.</param>
    public void Delete(string path)
    {
        Git.Changes[path] = true;
        File.Delete(Path.Combine(Root, path));
    }

    /// <summary>Writes <c>src/Directory.Packages.props</c>: Alpha at <paramref name="alpha"/>, Beta with <paramref name="beta"/>.</summary>
    /// <param name="alpha">Alpha's version.</param>
    /// <param name="beta">Beta's attributes.</param>
    public static string Packages(string alpha, string beta)
        => $"<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Alpha\" Version=\"{alpha}\" />\n    <PackageVersion Include=\"Beta\" {beta} />\n  </ItemGroup>\n</Project>\n";

    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
    {
        fileName.Should().Be(Path.Combine(Scripts, "mutation-targets.sh"));
        arguments.Should().Equal(Src);
        TargetListings++;
        return Task.FromResult(new ProcessResult(TargetsExitCode, Targets, TargetsExitCode == 0 ? "" : "cannot evaluate\n"));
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
    {
        var temporary = environment.GetValueOrDefault("TMPDIR");
        Attached.Add(new AttachedRun(fileName, arguments, workingDirectory, temporary, temporary is not null && Directory.Exists(temporary)));
        if (arguments[1] == "dotnet")
            return Task.FromResult(TestsExitCode);
        if (StrykerFailure is { } failure)
            throw failure;
        return Task.FromResult(StrykerExitCodes.GetValueOrDefault(arguments[arguments.ToList().IndexOf("--project") + 1]));
    }

    private Task ProjectAsync(string name, string properties)
        => WriteAsync($"src/{name}/{name}.csproj", $"<Project>\n  <PropertyGroup>{properties}</PropertyGroup>\n</Project>\n");

    private async Task SetUpAsync()
    {
        await ProjectAsync("App", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("Other", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("Third", "<IsMutationTarget>true</IsMutationTarget>");
        await ProjectAsync("App.Tests.Unit", "<IsTestCodeProject>True</IsTestCodeProject>");
        await ProjectAsync("Lib", "<IsMutationTarget>false</IsMutationTarget>");
        await WriteAsync(
            "src/Anichron.slnx",
            "<Solution>\n" + string.Concat(((string[])["App", "Other", "Third", "App.Tests.Unit", "Lib"])
                .Select(name => $"  <Project Path=\"{name}/{name}.csproj\" />\n")) + "</Solution>\n");
        await WriteAsync(
            "src/stryker-config.json",
            /*lang=json,strict*/ """{"stryker-config": {"mutate": ["!**/Migrations/**", "!**/App/Program.cs"], "since": {"ignore-changes-in": ["**/Fixtures/**"]}}}""");
        var packages = Packages("1.0.0", "Version=\"2.0.0\"");
        await WriteAsync("src/Directory.Packages.props", packages);
        Git.AtBase["src/Directory.Packages.props"] = packages;
        await WriteAsync("src/Other/Gadget.cs", "class Gadget {}\n");
        await WriteAsync("src/Lib/Kit.cs", "class Kit {}\n");
        await WriteAsync("src/App/Foo.cs", "class Foo {}\n");
        await WriteAsync("src/App/Sub/Bar.cs", "class Bar {}\n");
        await WriteAsync("src/App/obj/Debug/Foo.cs", "class Foo {}\n");
        await WriteAsync("src/App/bin/Debug/Foo.cs", "class Foo {}\n");
        await WriteAsync("src/App/notes.txt", "sealed class EfStore\n");
        await WriteAsync("src/App.Tests.Unit/FooTests.cs", "class FooTests {}\n");
        await WriteAsync("src/App/Store.cs", "interface IStore {}\nsealed class EfStore : IStore {}\n");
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
