using Anichron.Tools.Mutation;
using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Tests.Unit.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary>
/// The files of a repository at <c>base</c>: the mutation targets App, Other and Third, App's test project, and Lib,
/// which opts out. Runs <see cref="MutationChanged"/> in it against a <see cref="FakeMutationGit"/>, with the scripts
/// it starts faked.
/// </summary>
internal sealed class MutationWorkspace : IMutationScripts, IAsyncDisposable
{
    /// <summary>How the line that names what is left to the weekly run begins.</summary>
    public const string LeftOut = "not mutated (only the weekly full run does, or a run asked for with --weekly or by source file): ";

    private int recordings;
    private readonly ScratchDirectory directory = new(Path.GetTempPath(), "mutation-changed-");

    private MutationWorkspace()
    {
        Git = new FakeMutationGit(Root);
        Recorded = new RecordedCheckout(Root);
        Recorded.Environment["CI"] = "true";
    }

    public FakeMutationGit Git { get; }

    /// <summary>Where a run is recorded once <c>CI</c> is taken out of its environment.</summary>
    public RecordedCheckout Recorded { get; }

    /// <summary>What a run does with the output it is given: unit tests, or a sweep, by its project's folder.</summary>
    public Func<string?, TextWriter, Task> Prints { get; set; } = (_, _) => Task.CompletedTask;

    public string Root => directory.Path;

    public string Src => Path.Combine(Root, "src");

    /// <summary>What <c>scripts/mutation-targets.sh</c> prints.</summary>
    public string Targets { get; set; } = "App/App.csproj\nOther/Other.csproj\nThird/Third.csproj\n";

    /// <summary>The weekly-only targets it prints.</summary>
    public IReadOnlyList<string> WeeklyOnly { get; private set; } = [];

    /// <summary>What <c>scripts/mutation-targets.sh</c> exits with.</summary>
    public int TargetsExitCode { get; set; }

    /// <summary>What the unit tests of a project's folder exit with; 0 for any other.</summary>
    public Dictionary<string, int> TestsExitCodes { get; } = [];

    /// <summary>What a Stryker run exits with, by project; 0 for any other.</summary>
    public Dictionary<string, int> StrykerExitCodes { get; } = [];

    /// <summary>Thrown by every Stryker run.</summary>
    public Exception? StrykerFailure { get; set; }

    public List<ScriptRun> Runs { get; } = [];

    /// <summary>Whether a run keeps its steps' turns together.</summary>
    public ExpectedTurns Turns { get; } = new();

    /// <summary>Where the runs' temporary directories go, as <c>TMPDIR</c> would name it.</summary>
    public string TemporaryRoot { get; set; } = Path.GetTempPath();

    public int TargetListings { get; private set; }

    public static async Task<MutationWorkspace> CreateAsync()
    {
        var workspace = new MutationWorkspace();
        await workspace.SetUpAsync();
        return workspace;
    }

    public RunRecorder Recorder => Recorded.Recorder(MutationRun.Backend);

    public async ValueTask DisposeAsync()
    {
        directory.Dispose();
        await Recorded.DisposeAsync();
    }

    public async Task<Outcome> RunAsync(params string[] arguments)
    {
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var code = await Dispatched.RunAsync(
            "mutation-changed", ct => StartAsync(arguments, output, error, ct), error, CancellationToken.None);
        return new Outcome(code, output.ToString(), error.ToString());
    }

    public Task<int> StartAsync(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, CancellationToken ct)
        => MutationChangedTool.RunAsync(arguments, Git, Recorded, this, Recorder, Turns.RunAsync, new MutationChangedTool.Destinations(output, error, TemporaryRoot), ct);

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

    /// <summary>The result a run recorded for a source file of App as it is now: every mutant killed.</summary>
    /// <param name="source">The file, in App's folder.</param>
    /// <param name="killers">The killer sets, each the names of test files in App's test project.</param>
    public FileResult Killed(string source, params string[][] killers)
        => new($"src/App/{source}", killers.Length, 0, 0, 0, 0, killers.Length, KillerSets: new KillerSets(
            KillerSets.Hash(File.ReadAllText(Path.Combine(Src, "App", source))),
            [.. killers.Select(set => set.Select(test => $"src/App.Tests.Unit/{test}.cs").ToArray())]));

    /// <summary>Records a run of App, each newer than the one before.</summary>
    /// <param name="results">What came of its mutants.</param>
    public void Record(params FileResult[] results)
        => new RunStore(Recorded.CommonDirectory).Save(new MutationRun(
            MutationRun.Backend, new DateTimeOffset(1999, 12, 30, 0, recordings++, 0, TimeSpan.Zero), "other", "c0ffee", null, 60, 0,
            [new MutationStep("App", MutationStep.Mutation, null, [], null, [], 0, [], results, 0)]));

    /// <summary>Writes <c>src/Directory.Packages.props</c>: Alpha at <paramref name="alpha"/>, Beta with <paramref name="beta"/>.</summary>
    /// <param name="alpha">Alpha's version.</param>
    /// <param name="beta">Beta's attributes.</param>
    public static string Packages(string alpha, string beta)
        => $"<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Alpha\" Version=\"{alpha}\" />\n    <PackageVersion Include=\"Beta\" {beta} />\n  </ItemGroup>\n</Project>\n";

    /// <summary>Adds Tooling, a weekly-only target, and its test project, which includes a file of the UI's.</summary>
    public async Task AddToolingAsync()
    {
        WeeklyOnly = ["Tooling/Tooling.csproj"];
        await ProjectAsync("Tooling", "<IsMutatedWeeklyOnly>true</IsMutatedWeeklyOnly>");
        await WriteAsync(
            "src/Tooling.Tests.Unit/Tooling.Tests.Unit.csproj", "<Project>\n  <ItemGroup><None Include=\"../UI/tooling.json\" /></ItemGroup>\n</Project>\n");
        await WriteAsync("src/Tooling/Hammer.cs", "class Hammer {}\n");
        var solution = Path.Combine(Src, "Anichron.slnx");
        await File.WriteAllTextAsync(solution, (await File.ReadAllTextAsync(solution)).Replace(
            "</Solution>",
            "  <Project Path=\"Tooling/Tooling.csproj\" />\n  <Project Path=\"Tooling.Tests.Unit/Tooling.Tests.Unit.csproj\" />\n</Solution>",
            StringComparison.Ordinal));
    }

    public Task<TargetProjects> TargetsAsync(string root, CancellationToken ct)
    {
        root.Should().Be(Root);
        TargetListings++;
        return TargetsExitCode == 0
            ? Task.FromResult(new TargetProjects(Targets.Split('\n', StringSplitOptions.RemoveEmptyEntries), WeeklyOnly))
            : throw new ToolStopException("cannot evaluate", 2);
    }

    public async Task<int> UnitTestsAsync(string root, string? project, TextWriter? output, CancellationToken ct)
    {
        Runs.Add(new ScriptRun(root, null, null, false, project));
        if (output is not null)
            await Prints(null, output);
        return project is null ? 0 : TestsExitCodes.GetValueOrDefault(project);
    }

    public async Task<int> SweepAsync(string root, TurnKind turn, IReadOnlyList<string> arguments, string temporary, string reports, TextWriter? output, CancellationToken ct)
    {
        Runs.Add(new ScriptRun(root, arguments, temporary, Directory.Exists(temporary), Reports: reports, Turn: turn));
        if (StrykerFailure is { } failure)
            throw failure;
        var project = arguments[arguments.ToList().IndexOf("--project") + 1];
        if (output is not null)
            await Prints(Path.GetFileNameWithoutExtension(project), output);
        return StrykerExitCodes.GetValueOrDefault(project);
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

/// <summary>One run on the console: unit tests, or a sweep with its arguments and <c>TMPDIR</c>.</summary>
/// <param name="Root">The checkout it ran in.</param>
/// <param name="Arguments">A sweep's arguments; <c>null</c> for unit tests.</param>
/// <param name="Temporary">A sweep's <c>TMPDIR</c>.</param>
/// <param name="TemporaryExisted">Whether that directory existed when it started.</param>
/// <param name="TestsOf">The project whose unit tests ran; <c>null</c> for the whole suite or a sweep.</param>
/// <param name="Reports">The folder of a sweep's reports.</param>
/// <param name="Turn">How long a sweep says it takes.</param>
internal sealed record ScriptRun(
    string Root, IReadOnlyList<string>? Arguments, string? Temporary, bool TemporaryExisted, string? TestsOf = null, string? Reports = null, TurnKind? Turn = null);
