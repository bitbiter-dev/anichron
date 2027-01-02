using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationChangedRecordTests : IAsyncLifetime
{
    private MutationWorkspace ws = null!;

    public async ValueTask InitializeAsync()
    {
        ws = await MutationWorkspace.CreateAsync();
        ws.Recorded.Environment.Remove("CI");
    }

    public ValueTask DisposeAsync() => ws.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task EditAsync(string path, string content) => ws.ChangeAsync($"src/{path}", content);

    /// <summary>Writes the report of the sweep that runs.</summary>
    /// <param name="files">What it holds.</param>
    private Task ReportAsync(params (string File, string[] Statuses)[] files) => ReportInAsync(ws.Runs[^1].Reports!, files);

    private Task ReportInAsync(string folder, params (string File, string[] Statuses)[] files)
        => ws.WriteAsync(
            $"{folder}/reports/mutation-report.json",
            new JsonObject
            {
                ["files"] = new JsonObject(files.Select(file => KeyValuePair.Create<string, JsonNode?>(file.File, Reported(file.Statuses)))),
                ["testFiles"] = new JsonObject
                {
                    [$"{ws.Root}/src/App.Tests.Unit/FooTests.cs"] = new JsonObject { ["tests"] = new JsonArray(new JsonObject { ["id"] = "t" }) },
                },
            }.ToJsonString());

    /// <summary>A file with the text <c>abc</c>, its mutants covered and killed by the one test.</summary>
    /// <param name="statuses">Each mutant's status.</param>
    private static JsonObject Reported(string[] statuses)
    {
        var file = StrykerReports.File(statuses);
        file["source"] = "abc";
        foreach (var mutant in file["mutants"]!.AsArray())
            mutant!["killedBy"] = new JsonArray("t");
        return file;
    }

    private static KillerSets KillerSets
        => new("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", [["src/App.Tests.Unit/FooTests.cs"]]);

    private async Task SaysAsync(TextWriter output, params (double Seconds, string Line)[] lines)
    {
        foreach (var (seconds, line) in lines)
        {
            ws.Recorded.Timeline.Clock.Advance(TimeSpan.FromSeconds(seconds));
            await output.WriteAsync($"{line}\n".AsMemory(), Ct);
        }
    }

    /// <summary>What step <paramref name="step"/> was fingerprinted by, before it ran.</summary>
    /// <param name="step">Its place in the run.</param>
    private IReadOnlyList<string> PathspecsOf(int step) => ws.Recorded.Fingerprinted[step * 2];

    [Fact]
    public async Task AScopedRun_IsRecordedWithItsFilesPhasesAndTheReportItWrote()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.StrykerExitCodes["App.csproj"] = 1;
        ws.Prints = async (project, output) =>
        {
            if (project is null)
            {
                await SaysAsync(output, (3, "Running tests from App.Tests.Unit.dll"), (2, "passed"));
                return;
            }

            await SaysAsync(
                output,
                (1, "[INF] Analysis starting."),
                (2, "[INF] Building solution Anichron.slnx"),
                (4, "[INF] Number of tests found: 9. Initial test run started."),
                (8, "[INF] Capture mutant coverage using 'CoverageBasedTest' mode."),
                (16, "[INF] 3     total mutants will be tested"),
                (32, "[INF] Time Elapsed"));
            await ReportAsync(($"{ws.Root}/src/App/Foo.cs", ["Killed", "Survived", "Ignored"]), ("/elsewhere/Generated.cs", ["Killed"]));
        };

        (await ws.RunAsync("--base", "base")).ExitCode.Should().Be(1);

        var run = ws.Recorded.Run;
        run.Stack.Should().Be("backend");
        run.ExitCode.Should().Be(1);
        run.Steps.Should().HaveCount(2);
        run.Steps[0].Should().BeEquivalentTo(new
        {
            Project = "App",
            Kind = "unit tests",
            Whole = (string?)null,
            Files = Array.Empty<string>(),
            Phases = new Phase[] { new("build", 3), new("tests", 2) },
            Results = Array.Empty<FileResult>(),
            ExitCode = 0,
        });
        run.Steps[1].Should().BeEquivalentTo(new
        {
            Project = "App",
            Kind = "mutation",
            Whole = (string?)null,
            Phases = new Phase[] { new("analysis", 3), new("build", 4), new("initial test run", 8), new("coverage", 16), new("mutants", 32) },
            Results = new FileResult[] { new("src/App/Foo.cs", 1, 1, 0, 0, 0, 0, KillerSets: KillerSets), new("Generated.cs", 1, 0, 0, 0, 0, 0, KillerSets: KillerSets) },
            ExitCode = 1,
        });
        run.Steps[1].Files.Should().Equal("src/App/Foo.cs");
        ws.Runs.Select(script => script.Turn).Should().Equal(null, TurnKind.Short);
        ws.Recorded.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task EachSweep_HasAReportFolderOfItsOwn_InItsProject()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        await ws.RunAsync("--base", "base");
        await ws.RunAsync("--base", "base");

        var folders = ws.Runs.Select(run => run.Reports).OfType<string>().ToList();
        folders.Select(Path.GetDirectoryName).Should().Equal(
            $"{ws.Src}/App/StrykerOutput", $"{ws.Src}/Other/StrykerOutput", $"{ws.Src}/App/StrykerOutput", $"{ws.Src}/Other/StrykerOutput");
        folders.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task AReportAnotherRunWritesMeanwhile_IsNotTheSweeps()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.Prints = async (project, _) =>
        {
            if (project is null)
                return;
            await ReportInAsync("src/App/StrykerOutput/another", ("Another.cs", ["Survived"]));
            await ReportAsync(("Own.cs", ["Killed"]));
        };

        await ws.RunAsync("--base", "base");

        ws.Recorded.Run.Steps[1].Results.Should().ContainSingle().Which.File.Should().Be("Own.cs");
    }

    [Fact]
    public async Task ARunThatWritesNoReport_HasNoResults()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.Prints = (project, _) => project is null ? Task.CompletedTask : ReportInAsync("src/App/StrykerOutput/another", ("Another.cs", ["Survived"]));

        await ws.RunAsync("--base", "base");

        ws.Recorded.Run.Steps[1].Results.Should().BeEmpty();
        ws.Recorded.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task AProjectsFirstRun_HasTheResultsOfItsReport()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.Prints = (project, _) => project is null ? Task.CompletedTask : ReportAsync(("Foo.cs", ["Survived"]));

        await ws.RunAsync("--base", "base");

        ws.Recorded.Run.Steps[1].Results.Should().ContainSingle();
        ws.Recorded.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task AProjectRunWhole_IsRecordedWithTheReasonAndNoFiles()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App.Tests.Unit/Helper.cs", "class Helper { int h; }");

        await ws.RunAsync("--base", "base");

        var step = ws.Recorded.Run.Steps[1];
        step.Whole.Should().Be("changed beyond what a scoped run sees: App.Tests.Unit/Helper.cs (no test names App.Tests.Unit/Helper.cs)");
        step.Files.Should().BeEmpty();
        ws.Runs.Select(script => script.Turn).Should().Equal(null, TurnKind.Sweep);
    }

    [Fact]
    public async Task TheFullSweep_IsRecordedWithItsReason_AndItsUnitTestsAsEveryProjects()
    {
        await ws.RunAsync("--all");

        var run = ws.Recorded.Run;
        run.Steps.Select(step => (step.Project, step.Kind)).Should().Equal(
            ("every project", "unit tests"), ("App", "mutation"), ("Other", "mutation"), ("Third", "mutation"));
        run.Steps.Skip(1).Select(step => step.Whole).Should().OnlyContain(reason => reason == "asked for with --all");
        PathspecsOf(0).Should().Equal("src");
        ws.Recorded.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task TheInputs_AreTheSharedFilesTheProjectsItIsBuiltFromAndTheFilesItsTestsInclude()
    {
        await ws.WriteAsync("src/Lib/Lib.csproj", "<Project><ItemGroup><ProjectReference Include=\"../App/App.csproj\" /></ItemGroup></Project>");
        await ws.WriteAsync("src/App/App.csproj", "<Project><ItemGroup><ProjectReference Include=\"..\\Lib\\Lib.csproj\" /></ItemGroup></Project>");
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            "<Project><ItemGroup><ProjectReference Include=\"..\\App\\App.csproj\" /><None Include=\"..\\..\\docs\\*.sql\" /><None Include=\"..\\..\\docs\\one.md\" /></ItemGroup></Project>");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        await ws.RunAsync("--base", "base");

        string[] tools = [".config/dotnet-tools.json", "global.json", "scripts/stryker-sweep.sh"];
        string[] app = [.. tools, ":(glob)src/*", "src/App", "src/App.Tests.Unit", "src/Lib", ":(glob)src/../docs/*.sql", ":(literal)src/../docs/one.md"];
        PathspecsOf(0).Should().Equal(app);
        string[] other = [.. tools, ":(glob)src/*", "src/Other"];
        PathspecsOf(1).Should().Equal(other);
        PathspecsOf(2).Should().Equal(app);
    }

    [Theory]
    [InlineData]
    [InlineData("--all")]
    public async Task ARun_IsRecordedWithTheMergeBaseItPlannedFrom(params string[] arguments)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        await ws.RunAsync(["--base", "base", .. arguments]);

        ws.Recorded.Run.MergeBase.Should().Be(FakeMutationGit.MergeBase);
        ws.Recorded.Run.Retest.Should().BeNull();
    }

    [Fact]
    public async Task ARunThatStopsAtItsFirstSweep_IsRecordedWithEveryProjectItWasToMutate()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");
        ws.StrykerFailure = new ToolStopException("no lock");

        await ws.RunAsync("--base", "base");

        ws.Recorded.Run.Steps.Select(step => step.Kind).Should().Equal("unit tests", "unit tests", "mutation");
        ws.Recorded.Run.Planned.Should().Equal("App", "Other");
    }

    [Fact]
    public async Task EveryStep_RecordsWhatIsUncommittedInProjectsItDoesNotSweepToo()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        await ws.RunAsync("--base", "base");

        ws.Recorded.Compared.Should().HaveCount(4).And.AllSatisfy(pathspecs => pathspecs.Should().Equal(
            ".config/dotnet-tools.json", "global.json", "scripts/stryker-sweep.sh", ":(glob)src/*", "src/App", "src/App.Tests.Unit", "src/Other", "src/Third"));
    }

    [Fact]
    public async Task AWeeklySweep_IsRecordedWithItsReason()
    {
        await ws.AddToolingAsync();

        await ws.RunAsync("--weekly");

        ws.Recorded.Run.Steps.Select(step => (step.Project, step.Kind, step.Whole)).Should().Equal(
            ("Tooling", "unit tests", null), ("Tooling", "mutation", "asked for with --weekly"));
    }

    [Fact]
    public async Task TheFullSweep_NeedsNoMergeBase()
    {
        (await ws.RunAsync("--all")).ExitCode.Should().Be(0);

        ws.Recorded.Run.MergeBase.Should().BeNull();
    }

    [Theory]
    [InlineData("--print")]
    [InlineData("--matrix")]
    public async Task APlan_IsNotRecorded(string mode)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        await ws.RunAsync("--base", "base", mode);

        ws.Recorded.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task NothingToMutate_IsNotRecorded()
    {
        await ws.RunAsync("--base", "base");

        ws.Recorded.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task ARun_KeepsTheTurnsOfItsTestsAndSweepsTogether_AndAPrintedPlanNone()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await ws.PrintAsync();
        ws.Turns.Works.Should().Be(0);
        var steps = new List<bool>();
        ws.Prints = (_, _) =>
        {
            steps.Add(ws.Turns.Expecting);
            return Task.CompletedTask;
        };

        await ws.RunAsync("--base", "base");

        ws.Turns.Works.Should().Be(1);
        steps.Should().Equal(true, true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ARun_EndsItsTurnsOnceItIsRecorded_BeforeItDeletesItsTemporaryDirectory(int exitCode)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.StrykerExitCodes["App.csproj"] = exitCode;
        var existed = false;
        int? recorded = null;
        ws.Turns.Ended = () =>
        {
            existed = Directory.Exists(ws.Runs[^1].Temporary);
            recorded = ws.Recorded.Runs.Should().ContainSingle().Which.ExitCode;
        };

        await ws.RunAsync("--base", "base");

        existed.Should().BeTrue();
        recorded.Should().Be(exitCode);
        Directory.Exists(Path.GetDirectoryName(ws.Runs[^1].Temporary)).Should().BeFalse();
    }
}
