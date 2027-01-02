namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationChangedTests : IAsyncLifetime
{
    private const string unseen = "changed beyond what a scoped run sees";
    private const string exclusions = "\"-m\",\"!**/Migrations/**\",\"-m\",\"!**/App/Program.cs\"";
    private const string nothing = /*lang=json,strict*/ """{"scope":"changed","projects":[]}""";
    private MutationWorkspace ws = null!;

    public async ValueTask InitializeAsync() => ws = await MutationWorkspace.CreateAsync();

    public ValueTask DisposeAsync() => ws.DisposeAsync();

    private static string Whole(string project, string reason)
        => $$"""{"name":"{{project}}","project":"{{project}}.csproj","args":["--project","{{project}}.csproj"],"artifact":"mutation-part-{{project}}","reason":"{{reason}}"}""";

    private static string Scoped(string project, params string[] files)
        => $$"""{"name":"{{project}}","project":"{{project}}.csproj","args":["--project","{{project}}.csproj",{{string.Concat(files.Select(file => $"\"-m\",\"**/{file}\","))}}{{exclusions}}],"artifact":"mutation-part-{{project}}","mutates":[{{string.Join(',', files.Select(file => $"\"{file}\""))}}]}""";

    private static string Full(string reason)
        => $$"""{"scope":"full","projects":[{{Whole("App", reason)}},{{Whole("Other", reason)}},{{Whole("Third", reason)}}]}""";

    private static string Changed(params string[] entries) => $$"""{"scope":"changed","projects":[{{string.Join(',', entries)}}]}""";

    private Task EditAsync(string path, string content) => ws.ChangeAsync($"src/{path}", content);

    private async Task<string> PlannedAsync()
    {
        var outcome = await ws.PlanAsync();
        outcome.ExitCode.Should().Be(0, outcome.Error);
        return outcome.Output.TrimEnd('\n');
    }

    // Selection

    [Fact]
    public async Task NoChanges_SaysSoAndExitsZero()
    {
        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Output.Should().Be("nothing to mutate under src/ since base\n");
        ws.TargetListings.Should().Be(0, "nothing asks which projects are targets");
    }

    [Fact]
    public async Task ACommittedProductionChange_IsMutatedWithTheConfigExclusions()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        (await ws.PrintAsync()).Lines.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task EveryChangedSource_IsMutatedInOrder()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/Sub/Bar.cs", "class Bar { int y; }");
        await EditAsync("App/Baz.cs", "class Baz {}");

        (await ws.PrintAsync()).Lines.Should().ContainInConsecutiveOrder(
            "-m", "**/App/Baz.cs", "-m", "**/App/Foo.cs", "-m", "**/App/Sub/Bar.cs");
    }

    [Theory]
    [InlineData("FooTests", "App/Foo.cs")]
    [InlineData("FooHttpTests", "App/Foo.cs")]
    [InlineData("EfStoreTests", "App/Store.cs")]
    public async Task ATestChange_MutatesTheSourceItNames(string test, string source)
    {
        await EditAsync($"App.Tests.Unit/{test}.cs", $"class {test} {{ int t; }}");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().ContainInConsecutiveOrder("-m", $"**/{source}");
    }

    [Fact]
    public async Task TestsOfNoProductionProject_AreNamedAndDoNotFailTheRun()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Rules.Tests.Unit/RulesTests.cs", "class RulesTests { int t; }");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().HaveElementAt(0, "not mutated (tests of no mutation target project): Rules.Tests.Unit/RulesTests.cs");
    }

    [Fact]
    public async Task ADeletedSource_IsNotMutatedAndLeavesTheOtherChangesScoped()
    {
        ws.Delete("src/App/Sub/Bar.cs");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        (await ws.PrintAsync()).Lines.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task ADeletedTestThatNamesNoSource_RunsItsProjectWhole_WithoutAskingForSourceFiles()
    {
        ws.Delete("src/App.Tests.Unit/OrphanTests.cs");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: App.Tests.Unit/OrphanTests.cs");
    }

    [Theory]
    [InlineData("None")]
    [InlineData("Content")]
    [InlineData("EmbeddedResource")]
    public async Task AFileItsUnitTestsInclude_RunsTheirProjectWhole(string item)
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            $"<Project>\n  <ItemGroup>\n    <{item} Include=\"../UI/stryker/a.fixture.json\" Link=\"a.json\" />\n  </ItemGroup>\n</Project>\n");
        await EditAsync("UI/stryker/a.fixture.json", "{}");

        (await ws.PrintAsync()).Lines.Should().Equal(
            $"running App whole: {unseen}: UI/stryker/a.fixture.json",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task AFileItsUnitTestsInclude_RunsTheirProjectWhole_ThoughNoScopedRunReadsIt()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            "<Project>\n  <ItemGroup><None Include=\"../UI/Fixtures/a.json\" /></ItemGroup>\n</Project>\n");
        await EditAsync("UI/Fixtures/a.json", "{}");
        await EditAsync("UI/Fixtures/b.json", "{}");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: UI/Fixtures/a.json");
    }

    [Fact]
    public async Task AFileItsUnitTestsIncludeWithBackslashes_RunsTheirProjectWhole()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project>\n  <ItemGroup><None Include=\"..\\UI\\a.json\" /></ItemGroup>\n</Project>\n");
        await EditAsync("UI/a.json", "{}");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: UI/a.json");
    }

    [Fact]
    public async Task TheFilesUnitTestsInclude_AreAskedForOneByOne_AsLiteralPathsOrGlobs()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            "<Project>\n  <ItemGroup><None Include=\"../UI/a.json\" /><None Include=\"../UI/*.txt\" /></ItemGroup>\n</Project>\n");

        await ws.PlanAsync();

        ws.Git.Pathspecs.Skip(2).Should().SatisfyRespectively(
            first => first.Should().Equal(":(literal)src/UI/a.json"),
            second => second.Should().Equal(":(glob)src/UI/*.txt"));
    }

    [Theory]
    [InlineData("Bursts\\Fixtures\\*.jpg", "App.Tests.Unit/Bursts/Fixtures/b.jpg")]
    [InlineData("../UI/**/*.json", "UI/deep/er/b.json")]
    public async Task AFileAGlobItsUnitTestsIncludeMatches_RunsTheirProjectWhole(string include, string changed)
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj", $"<Project>\n  <ItemGroup><EmbeddedResource Include=\"{include}\" /></ItemGroup>\n</Project>\n");
        await EditAsync(changed, "x");
        await EditAsync("UI/b.png", "x");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: {changed}");
    }

    [Fact]
    public async Task AFileTwoIncludesMatch_IsNamedOnce()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            "<Project>\n  <ItemGroup><None Include=\"../UI/a.json\" /><None Include=\"../UI/*.json\" /></ItemGroup>\n</Project>\n");
        await EditAsync("UI/a.json", "{}");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: UI/a.json");
    }

    [Fact]
    public async Task AFileItsUnitTestsIncludeDeleted_RunsTheirProjectWhole()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project>\n  <ItemGroup><None Include=\"../UI/Fixtures/a.json\" /></ItemGroup>\n</Project>\n");
        await ws.WriteAsync("src/UI/Fixtures/a.json", "{}");
        ws.Delete("src/UI/Fixtures/a.json");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: UI/Fixtures/a.json");
    }

    [Fact]
    public async Task AFileItsUnitTestsIncludeTwice_IsNamedOnce()
    {
        await ws.WriteAsync(
            "src/App.Tests.Unit/App.Tests.Unit.csproj",
            "<Project>\n  <ItemGroup>\n    <None Include=\"../UI/a.json\" />\n    <Content Include=\"../UI/a.json\" />\n  </ItemGroup>\n</Project>\n");
        await EditAsync("UI/a.json", "{}");

        (await ws.PrintAsync()).Lines.Should().HaveElementAt(0, $"running App whole: {unseen}: UI/a.json");
    }

    [Fact]
    public async Task AFileOnlyAProjectThatIsNoTestIncludes_MeansNothingToMutate()
    {
        await ws.WriteAsync(
            "src/App/App.csproj",
            "<Project>\n  <PropertyGroup><IsMutationTarget>true</IsMutationTarget></PropertyGroup>\n  <ItemGroup><None Include=\"../UI/a.json\" /></ItemGroup>\n</Project>\n");
        await EditAsync("UI/a.json", "{}");

        (await ws.PrintAsync()).Output.Should().StartWith("nothing to mutate");
    }

    [Fact]
    public async Task AFileTheUnitTestsOfNoTargetInclude_MeansNothingToMutate()
    {
        await ws.WriteAsync(
            "src/Anichron.slnx",
            "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib.Tests.Unit/Lib.Tests.Unit.csproj\" />\n</Solution>\n");
        await ws.WriteAsync(
            "src/Lib.Tests.Unit/Lib.Tests.Unit.csproj", "<Project>\n  <ItemGroup><None Include=\"../UI/a.json\" /></ItemGroup>\n</Project>\n");
        await EditAsync("UI/a.json", "{}");

        (await ws.PrintAsync()).Output.Should().StartWith("nothing to mutate");
    }

    [Fact]
    public async Task ChangesOutsideSrcAlone_MeanNothingToMutate()
    {
        await ws.ChangeAsync("docs/notes.md", "notes 2");

        (await ws.PrintAsync()).Output.Should().StartWith("nothing to mutate");
    }

    [Fact]
    public async Task AProjectRunWhole_NamesNoneOfItsChangedSources()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/App.props", "<Project />");

        (await ws.PrintAsync()).Lines.Should().Equal(
            $"running App whole: {unseen}: App/App.props",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task ALockFileChangeAlone_RunsOnlyItsProjectWhole()
    {
        await EditAsync("App/packages.lock.json", "{}");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().Equal(
            $"running App whole: {unseen}: App/packages.lock.json",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task ASharedBuildInput_RunsEveryTargetProject()
    {
        await EditAsync("Directory.Build.props", "<Project />");

        var outcome = await ws.PrintAsync();

        outcome.Error.Should().Be("running every mutation target project: a shared build input changed: Directory.Build.props\n");
        outcome.Lines.Where(line => line.EndsWith(".csproj", StringComparison.Ordinal))
            .Should().Equal("App.csproj", "Other.csproj", "Third.csproj");
        outcome.Lines.Should().HaveCount(3 * 6);
    }

    // Unmapped test changes

    [Fact]
    public async Task UnmappedTestChanges_AreNamedAndFail()
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        await EditAsync("App.Tests.Unit/AbandonedTests.cs", "class AbandonedTests { int t; }");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Output.Should().BeEmpty();
        outcome.Error.Should().Be(
            "changed test files that name no single source file:\n  App.Tests.Unit/AbandonedTests.cs\n  App.Tests.Unit/OrphanTests.cs\n"
            + "pass the source files they cover, relative to src/, e.g.\n"
            + "  scripts/mutation-changed.sh Anichron.API/Endpoints/AdminUserEndpoints.cs\n");
    }

    [Theory]
    [InlineData("App/Sub/Bar.cs")]
    [InlineData("src/App/Sub/Bar.cs")]
    public async Task ExplicitSourceFiles_AreMutatedAndAcknowledgeTheUnmappedTests(string file)
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");

        var outcome = await ws.PrintAsync(file);

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().Be("changed test files that name no single source file:\n  App.Tests.Unit/OrphanTests.cs\n");
        outcome.Lines.Should().ContainInConsecutiveOrder("-m", "**/App/Sub/Bar.cs");
    }

    [Fact]
    public async Task AChangedTestSupportFile_RunsItsProjectWhole_WithoutAskingForSourceFiles()
    {
        await EditAsync("App.Tests.Unit/FooFakes.cs", "class FooFakes {}");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().BeEmpty();
        outcome.Lines.Should().Equal(
            $"running App whole: {unseen}: App.Tests.Unit/FooFakes.cs (no test names App.Tests.Unit/FooFakes.cs)",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task AChangedTestSupportFile_DoesNotAnswerForAnUnmappedTest()
    {
        await EditAsync("App.Tests.Unit/FooFakes.cs", "class FooFakes {}");
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().StartWith(
            "changed test files that name no single source file:\n  App.Tests.Unit/OrphanTests.cs\npass the source files");
    }

    [Fact]
    public async Task AnExplicitFileThatDoesNotExist_IsRefused()
    {
        var outcome = await ws.PrintAsync("App/Missing.cs");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: explicit source file not found under src/: App/Missing.cs\n");
    }

    [Fact]
    public async Task AStemThatCannotBeShortened_EndsTheSearchAsUnmapped()
    {
        await EditAsync("App.Tests.Unit/lowerTests.cs", "class lowerTests {}");
        await EditAsync("App.Tests.Unit/Odd_Tests.cs", "class Odd_Tests {}");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().Contain("  App.Tests.Unit/Odd_Tests.cs\n  App.Tests.Unit/lowerTests.cs\n");
    }

    // Arguments

    [Fact]
    public async Task AnUnknownBase_IsRefused()
    {
        var outcome = await ws.RunAsync("--base", "no-such-ref", "--print");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: cannot find a merge-base with 'no-such-ref'; fetch it or pass --base <ref>\n");
    }

    [Fact]
    public async Task ABaseWithoutARef_IsAUsageError()
    {
        var outcome = await ws.RunAsync("--print", "--base");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: --base needs a ref\n");
    }

    [Fact]
    public async Task TheBaseDefaultsToOriginMaster()
        => (await ws.RunAsync("--print")).Error.Should().Contain("'origin/master'");

    [Theory]
    [InlineData("--print")]
    [InlineData("App/Foo.cs")]
    public async Task AllWithPrintOrSourceFiles_IsAUsageError(string argument)
    {
        var outcome = await ws.RunAsync("--all", argument);

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: --all takes neither --print nor source files\n");
        ws.Runs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("--print", "--matrix")]
    [InlineData("--matrix", "--print")]
    public async Task PrintAndMatrix_AreAUsageError(string first, string second)
    {
        var outcome = await ws.RunAsync("--all", first, second);

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: --print and --matrix exclude each other\n");
        outcome.Output.Should().BeEmpty();
    }

    [Fact]
    public async Task AModeGivenTwice_IsThatMode()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        (await ws.PrintAsync("--print")).Lines.Should().StartWith(["--project", "App.csproj"]);
    }

    [Fact]
    public async Task EachChangedProject_GetsARunOfItsOwn()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await ws.PrintAsync()).Lines.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs",
            "--project", "Other.csproj", "-m", "**/Other/Gadget.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task AFileInAnOptedOutProject_RunsEveryTarget_AsCIDoes()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().Be(
            "running every mutation target project: changed outside every mutation target project: Lib/Kit.cs\n");
        outcome.Lines.Should().Contain("Other.csproj")
            .And.NotContain("**/App/Foo.cs")
            .And.NotContain("**/Lib/Kit.cs");
    }

    [Fact]
    public async Task OnlyFilesOutsideTheTargets_StillRunEveryTarget()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().StartWith("running every mutation target project");
        outcome.Lines.Should().Contain("App.csproj");
    }

    [Fact]
    public async Task FailingToListTheTargets_ExitsTwo()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.TargetsExitCode = 2;

        var outcome = await ws.PrintAsync();

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: cannot evaluate\n");
    }

    [Fact]
    public async Task NoTargets_ExitsTwo()
    {
        ws.Targets = "";

        var outcome = await ws.RunAsync("--all", "--matrix");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().EndWith("scripts/mutation-targets.sh listed no projects\n");
    }

    [Fact]
    public async Task TheTargets_AreListedOnce()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("App.Tests.Unit/FooTests.cs", "class FooTests { int t; }");

        await ws.PrintAsync();

        ws.TargetListings.Should().Be(1);
    }

    // Weekly-only projects

    private const string leftOut = "not mutated (only the weekly full run does, or a run asked for with --weekly or by source file): ";

    [Theory]
    [InlineData("Tooling/Hammer.cs")]
    [InlineData("Tooling/Tooling.csproj")]
    [InlineData("Tooling/packages.lock.json")]
    [InlineData("Tooling.Tests.Unit/HammerTests.cs")]
    [InlineData("Tooling.Tests.Unit/OrphanTests.cs")]
    [InlineData("Tooling.Tests.Unit/Fakes.cs")]
    [InlineData("Tooling.Tests.Unit/packages.lock.json")]
    [InlineData("UI/tooling.json")]
    public async Task AChangeToAWeeklyOnlyProject_PlansNothing_AndSaysWhy(string path)
    {
        await ws.AddToolingAsync();
        await EditAsync(path, "<Project />");

        var plan = await ws.PlanAsync();
        var run = await ws.RunAsync("--base", "base");

        plan.Output.Should().Be(nothing + "\n");
        plan.Error.Should().Be($"{leftOut}{path}\nnothing to mutate under src/ since base\n");
        run.Should().Be(new Outcome(0, plan.Error, ""));
        ws.Runs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Tooling/Hammer.cs")]
    [InlineData("Tooling.Tests.Unit/OrphanTests.cs")]
    public async Task ADeletedFileOfAWeeklyOnlyProject_PlansNothing_AndIsNamed(string path)
    {
        await ws.AddToolingAsync();
        ws.Delete($"src/{path}");

        var plan = await ws.PlanAsync();

        plan.Output.Should().Be(nothing + "\n");
        plan.Error.Should().StartWith(leftOut + path + "\n");
    }

    [Fact]
    public async Task AChangeToAWeeklyOnlyProjectAndAnother_MutatesOnlyTheOther()
    {
        await ws.AddToolingAsync();
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Tooling/Hammer.cs", "class Hammer { int h; }");
        await EditAsync("Tooling/Anvil.cs", "class Anvil {}");

        var plan = await ws.PlanAsync();

        plan.Output.TrimEnd('\n').Should().Be(Changed(Scoped("App", "App/Foo.cs")));
        plan.Error.Should().Be(leftOut + "Tooling/Anvil.cs Tooling/Hammer.cs\n");
    }

    [Fact]
    public async Task AChangeThatRunsEveryTarget_LeavesOutTheWeeklyOnlyOnes()
    {
        await ws.AddToolingAsync();
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var plan = await ws.PlanAsync();

        plan.Output.TrimEnd('\n').Should().Be(Full("changed outside every mutation target project: Lib/Kit.cs"));
        plan.Error.Should().Be(
            "running every mutation target project but the weekly-only ones: changed outside every mutation target project: Lib/Kit.cs\n");
    }

    [Fact]
    public async Task EveryOtherTargetRunWhole_IsTheFullScope()
    {
        await ws.AddToolingAsync();
        foreach (var project in (string[])["App", "Other", "Third"])
            await EditAsync($"{project}/notes.md", "x");

        (await PlannedAsync()).Should().StartWith("""{"scope":"full",""");
    }

    [Fact]
    public async Task ASourceFileOfAWeeklyOnlyProjectPassedByHand_IsMutatedBesideTheChanges()
    {
        await ws.AddToolingAsync();
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Tooling/Hammer.cs", "class Hammer { int h; }");
        await EditAsync("Tooling.Tests.Unit/HammerTests.cs", "class HammerTests {}");

        var outcome = await ws.RunAsync("--base", "base", "Tooling/Hammer.cs");

        outcome.Output.Should().StartWith(leftOut + "Tooling.Tests.Unit/HammerTests.cs\n");
        StrykerRuns.Select(run => string.Join(' ', run.Arguments!.Take(4))).Should().Equal(
            "--project App.csproj -m **/App/Foo.cs", "--project Tooling.csproj -m **/Tooling/Hammer.cs");
        ws.Runs.Take(2).Should().Equal(UnitTestsOf("App"), UnitTestsOf("Tooling"));
    }

    [Fact]
    public async Task ASourceFileOfAWeeklyOnlyProjectPassedByHand_RunsItsProjectToo_WhenEveryTargetRuns()
    {
        await ws.AddToolingAsync();
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await ws.PrintAsync("Tooling/Hammer.cs");

        outcome.Error.Should().StartWith("running every mutation target project: ");
        outcome.Lines.Where(line => line.EndsWith(".csproj", StringComparison.Ordinal))
            .Should().Equal("App.csproj", "Other.csproj", "Third.csproj", "Tooling.csproj");
    }

    [Fact]
    public async Task Weekly_RunsTheWeeklyOnlyProjectsWhole_AfterTheirUnitTests()
    {
        await ws.AddToolingAsync();
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        var outcome = await ws.RunAsync("--weekly");

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().Be("running every weekly-only project: asked for with --weekly\n");
        ws.Runs.Should().HaveCount(2).And.HaveElementAt(0, UnitTestsOf("Tooling"));
        ws.Runs[1].Arguments.Should().Equal("--project", "Tooling.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task Weekly_WithoutAWeeklyOnlyProject_ExitsTwo()
    {
        var outcome = await ws.RunAsync("--weekly");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: no project is mutated weekly only\n");
    }

    [Theory]
    [InlineData("--all")]
    [InlineData("--print")]
    [InlineData("--matrix")]
    [InlineData("App/Foo.cs")]
    public async Task Weekly_TakesOnlyABase(string argument)
    {
        var outcome = await ws.RunAsync("--weekly", argument);

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: --weekly takes only --base\n");
    }

    [Fact]
    public async Task All_PlansTheWeeklyOnlyProjectsToo()
    {
        await ws.AddToolingAsync();

        const string reason = "asked for with --all";
        (await ws.PlanAsync("--all")).Output.TrimEnd('\n').Should().Be(
            $$"""{"scope":"full","projects":[{{Whole("App", reason)}},{{Whole("Other", reason)}},{{Whole("Third", reason)}},{{Whole("Tooling", reason)}}]}""");
    }

    // The plan

    [Fact]
    public async Task NoBackendChange_PlansNothing()
    {
        await EditAsync("Anichron.UI/a.ts", "x");
        await ws.ChangeAsync("docs/notes.md", "more");

        var outcome = await ws.PlanAsync();

        outcome.Output.Should().Be(nothing + "\n");
        outcome.Error.Should().Be("nothing to mutate under src/ since base\n");
    }

    [Fact]
    public async Task ChangedSources_PlanOneScopedRunPerProject()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Foo.cs"), Scoped("Other", "Other/Gadget.cs")));
    }

    [Fact]
    public async Task AScopedRun_DoesNotHaveToMutateAChangedFileTheConfigExcludes()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/Program.cs", "class Program { int x; }");

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"App","project":"App.csproj","args":["--project","App.csproj","-m","**/App/Foo.cs","-m","**/App/Program.cs",{{exclusions}}],"artifact":"mutation-part-App","mutates":["App/Foo.cs"]}"""));
    }

    [Fact]
    public async Task AScopedRunOfExcludedFilesOnly_HasNothingItMustMutate()
    {
        await EditAsync("App/Program.cs", "class Program { int x; }");

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"App","project":"App.csproj","args":["--project","App.csproj","-m","**/App/Program.cs",{{exclusions}}],"artifact":"mutation-part-App","mutates":[]}"""));
    }

    [Fact]
    public async Task AMappedTest_PlansItsSource()
    {
        await EditAsync("App.Tests.Unit/FooTests.cs", "class FooTests { int t; }");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Foo.cs")));
    }

    [Fact]
    public async Task AnUnmappedTest_PlansASinceRunOfItsProject()
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        const string mergeBase = FakeMutationGit.MergeBase;

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"App (changed tests)","project":"App.csproj","args":["--project","App.csproj","--since:{{mergeBase}}",{{exclusions}}],"artifact":"mutation-part-App (changed tests)"}"""));
    }

    [Fact]
    public async Task TheSinceRun_LeavesTheChangedSourcesToTheScopedRun()
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        const string mergeBase = FakeMutationGit.MergeBase;

        (await PlannedAsync()).Should().Be(Changed(
            Scoped("App", "App/Foo.cs"),
            $$"""{"name":"App (changed tests)","project":"App.csproj","args":["--project","App.csproj","--since:{{mergeBase}}",{{exclusions}},"-m","!**/App/Foo.cs"],"artifact":"mutation-part-App (changed tests)"}"""));
    }

    [Theory]
    [InlineData("Lib.Tests.Unit/OrphanTests.cs", "class OrphanTests {}")]
    [InlineData("Lib.Tests.Unit/KitTests.cs", "class KitTests {}")]
    [InlineData("Lib.Tests.Unit/Fake.cs", "class Fake {}")]
    public async Task ATestOfAProjectThatIsNoTarget_PlansNothingAndIsNamed(string path, string content)
    {
        await EditAsync(path, content);

        var outcome = await ws.PlanAsync();

        outcome.Output.Should().Be(nothing + "\n");
        outcome.Error.Should().StartWith($"not mutated (tests of no mutation target project): {path}\n");
    }

    [Theory]
    [InlineData("stryker-config.json", /*lang=json,strict*/ """{"stryker-config": {"mutate": []}}""")]
    [InlineData("Directory.Build.props", "<Project />")]
    [InlineData(".editorconfig", "root = true")]
    [InlineData("Anichron.slnx", "<Solution />")]
    [InlineData("Directory.Build.targets", "<Project />")]
    public async Task AChangedRootBuildInput_PlansTheFullMatrix(string path, string content)
    {
        await EditAsync(path, content);

        var outcome = await ws.PlanAsync();

        var reason = $"a shared build input changed: {path}";
        outcome.Output.Should().Be(Full(reason) + "\n");
        outcome.Error.Should().Be($"running every mutation target project: {reason}\n");
    }

    [Fact]
    public async Task AChangedNonCSharpFile_PlansItsProjectWholeAndOnlyIt()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/App.props", "<Project />");

        var outcome = await ws.PlanAsync();

        outcome.Output.Should().Be(Changed(Whole("App", $"{unseen}: App/App.props")) + "\n");
        outcome.Error.Should().Be($"running App whole: {unseen}: App/App.props\n");
    }

    [Fact]
    public async Task AProjectNotRunWhole_KeepsItsScopedRun()
    {
        await EditAsync("App/App.props", "<Project />");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/App.props"), Scoped("Other", "Other/Gadget.cs")));
    }

    [Fact]
    public async Task AProjectRunWhole_DropsItsChangedTestsRun()
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        await EditAsync("App/App.props", "<Project />");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/App.props")));
    }

    [Theory]
    [InlineData("App/Sub/Bar.cs")]
    [InlineData("App.Tests.Unit/Helper.cs")]
    [InlineData("Lib.Tests.Unit/KitTests.cs")]
    public async Task ADeletedSourceOrTestSupportFile_PlansNothing(string path)
    {
        await ws.WriteAsync($"src/{path}", "class Gone {}");
        ws.Delete($"src/{path}");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task ADeletedSourceOfAProjectThatIsNoTarget_PlansTheFullMatrix()
    {
        ws.Delete("src/Lib/Kit.cs");

        (await PlannedAsync()).Should().Be(Full("changed outside every mutation target project: Lib/Kit.cs"));
    }

    [Theory]
    [InlineData("FooTests", "App/Foo.cs")]
    [InlineData("FooHttpTests", "App/Foo.cs")]
    [InlineData("EfStoreTests", "App/Store.cs")]
    public async Task ADeletedTest_PlansTheSourceItNames(string test, string source)
    {
        ws.Delete($"src/App.Tests.Unit/{test}.cs");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", source)));
    }

    [Fact]
    public async Task ADeletedTestThatNamesNoSource_PlansItsProjectWhole()
    {
        ws.Delete("src/App.Tests.Unit/OrphanTests.cs");
        ws.Delete("src/App/Sub/Bar.cs");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App.Tests.Unit/OrphanTests.cs")));
    }

    [Fact]
    public async Task ASourceDeletedWithItsTest_PlansNothing()
    {
        ws.Delete("src/App/Sub/Bar.cs");
        ws.Delete("src/App.Tests.Unit/BarTests.cs");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task ADeletedTestWhoseNamesakeIsDeletedInAnotherProject_PlansItsProjectWhole()
    {
        ws.Delete("src/Other/Gadget.cs");
        ws.Delete("src/App.Tests.Unit/GadgetTests.cs");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App.Tests.Unit/GadgetTests.cs")));
    }

    [Theory]
    [InlineData("FooHttp", "FooHttpTests")]
    [InlineData("Sub/Bar", "BarHttpTests")]
    [InlineData("FooHttp", "FooHttpRetryTests")]
    public async Task ADeletedTestWhoseNearestNamesakeIsDeletedWithIt_PlansNothing(string source, string test)
    {
        ws.Delete($"src/App/{source}.cs");
        ws.Delete($"src/App.Tests.Unit/{test}.cs");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task ASourceMovedWithinItsProjectWithItsTest_PlansTheMovedSource()
    {
        ws.Delete("src/App/Sub/Bar.cs");
        ws.Delete("src/App.Tests.Unit/BarTests.cs");
        await EditAsync("App/Bar.cs", "class Bar {}");
        await EditAsync("App.Tests.Unit/Moved/BarTests.cs", "class BarTests {}");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Bar.cs")));
    }

    [Fact]
    public async Task ASourceRenamedWithItsTest_PlansOnlyTheNewSource()
    {
        ws.Delete("src/App/Sub/Bar.cs");
        ws.Delete("src/App.Tests.Unit/BarTests.cs");
        await EditAsync("App/Baz.cs", "class Baz {}");
        await EditAsync("App.Tests.Unit/BazTests.cs", "class BazTests {}");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Baz.cs")));
    }

    [Fact]
    public async Task ASourceMovedBetweenProjects_PlansOnlyTheNewOne()
    {
        ws.Delete("src/App/Sub/Bar.cs");
        await EditAsync("Other/Bar.cs", "class Bar {}");

        (await PlannedAsync()).Should().Be(Changed(Scoped("Other", "Other/Bar.cs")));
    }

    [Fact]
    public async Task AVersionBump_PlansWholeTheProjectsWhoseLockFilesChanged()
    {
        await EditAsync("Directory.Packages.props", MutationWorkspace.Packages("1.1.0", "Version=\"2.0.0\""));
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("App.Tests.Unit/packages.lock.json", "{}");
        await EditAsync("Other/packages.lock.json", "{}");

        (await PlannedAsync()).Should().Be(Changed(
            Whole("App", $"{unseen}: App.Tests.Unit/packages.lock.json App/packages.lock.json"),
            Whole("Other", $"{unseen}: Other/packages.lock.json")));
    }

    [Fact]
    public async Task AVersionOnlyCentralPackageChange_PlansNothing()
    {
        await EditAsync("Directory.Packages.props", MutationWorkspace.Packages("1.1.0", "Version=\"2.1.0\""));

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Theory]
    [InlineData("1.0.0", "Version=\"2.0.0\" PrivateAssets=\"all\"")]
    [InlineData("1.0.0", "Version=\"2.0.0\" />\n    <PackageVersion Include=\"Gamma\" Version=\"3.0.0\"")]
    public async Task ACentralPackageChangeBeyondVersions_PlansTheFullMatrix(string alpha, string beta)
    {
        await EditAsync("Directory.Packages.props", MutationWorkspace.Packages(alpha, beta));

        (await ws.PlanAsync()).Error.Should().Be(
            "running every mutation target project: a central package change beyond versions: Directory.Packages.props\n");
    }

    [Fact]
    public async Task ARenamedPackage_IsAChangeBeyondVersions()
    {
        await EditAsync(
            "Directory.Packages.props",
            MutationWorkspace.Packages("1.0.0", "Version=\"2.0.0\"").Replace("\"Alpha\"", "\"Gamma\"", StringComparison.Ordinal));

        (await ws.PlanAsync()).Error.Should().Contain("a central package change beyond versions");
    }

    [Fact]
    public async Task ACentralPackageFileAddedSinceTheBase_PlansTheFullMatrix()
    {
        ws.Git.AtBase.Remove("src/Directory.Packages.props");
        await EditAsync("Directory.Packages.props", MutationWorkspace.Packages("1.0.0", "Version=\"2.0.0\""));

        (await ws.PlanAsync()).Error.Should().Contain("a central package change beyond versions");
    }

    [Fact]
    public async Task ADeletedCentralPackageFile_PlansTheFullMatrix()
    {
        ws.Delete("src/Directory.Packages.props");

        (await ws.PlanAsync()).Error.Should().Contain("a central package change beyond versions");
    }

    [Fact]
    public async Task AFileOutsideEveryDotNetProject_PlansNothing()
    {
        await EditAsync("tools/x.sh", "x");
        await EditAsync("README.md", "x");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task ANonCSharpFileInTheTestsOfAProjectThatIsNoTarget_PlansNothing()
    {
        await EditAsync("Lib.Tests.Unit/packages.lock.json", "{}");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task ANonCSharpFileInAProjectThatIsNoTarget_PlansTheFullMatrix()
    {
        await EditAsync("Lib/Lib.props", "<Project />");

        (await ws.PlanAsync()).Error.Should().Be(
            "running every mutation target project: changed outside every mutation target project: Lib/Lib.props\n");
    }

    [Fact]
    public async Task ABumpReachingAProjectThatIsNoTarget_PlansWholeOnlyTheTargetsWhoseLockFilesChanged()
    {
        await EditAsync("Directory.Packages.props", MutationWorkspace.Packages("1.1.0", "Version=\"2.0.0\""));
        await EditAsync("Lib/packages.lock.json", "{}");
        await EditAsync("App.Tests.Unit/packages.lock.json", "{}");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App.Tests.Unit/packages.lock.json")));
    }

    [Fact]
    public async Task AChangedTestSupportFile_PlansItsProjectWholeAndTheOthersScoped()
    {
        await EditAsync("App.Tests.Unit/Helper.cs", "class Helper { int h; }");
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await PlannedAsync()).Should().Be(Changed(
            Whole("App", $"{unseen}: App.Tests.Unit/Helper.cs"), Scoped("Other", "Other/Gadget.cs")));
    }

    [Fact]
    public async Task AChangeOutsideEveryTarget_PlansTheFullMatrix()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await ws.PlanAsync();

        outcome.Output.Should().Be(Full("changed outside every mutation target project: Lib/Kit.cs") + "\n");
        outcome.Error.Should().Be("running every mutation target project: changed outside every mutation target project: Lib/Kit.cs\n");
    }

    [Fact]
    public async Task SeveralReasons_AreJoined()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");
        await EditAsync("Directory.Build.props", "<Project />");
        await EditAsync(".editorconfig", "root = true");

        (await ws.PlanAsync()).Error.Should().Be(
            "running every mutation target project: a shared build input changed: .editorconfig Directory.Build.props; "
            + "changed outside every mutation target project: Lib/Kit.cs\n");
    }

    [Fact]
    public async Task GitIsAskedForTheChangedSourcesThenEveryChangedPath_LeavingOutWhatNoStrykerRunReads()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        await ws.PlanAsync();

        ws.Git.Pathspecs.Should().SatisfyRespectively(
            sources => sources.Should().Equal("src/*.cs", ":(exclude,glob)src/**/Fixtures/**"),
            every => every.Should().Equal("src", ":(exclude,glob)src/**/Fixtures/**"));
    }

    [Fact]
    public async Task AConfigWithoutSince_LeavesNothingOut()
    {
        await EditAsync("stryker-config.json", /*lang=json,strict*/ """{"stryker-config": {"mutate": []}}""");

        await ws.PlanAsync();

        ws.Git.Pathspecs.Should().SatisfyRespectively(
            sources => sources.Should().Equal("src/*.cs"),
            every => every.Should().Equal("src"));
    }

    [Fact]
    public async Task AChangedAppSettings_PlansItsProjectWhole()
    {
        await EditAsync("App/appsettings.json", "{}");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/appsettings.json")));
    }

    [Fact]
    public async Task EveryTargetRunWholeForItsOwnChange_IsTheFullScope()
    {
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("Other/packages.lock.json", "{}");
        await EditAsync("Third/packages.lock.json", "{}");

        (await PlannedAsync()).Should().StartWith("{\"scope\":\"full\"");
    }

    private Task ToolsAsync(string stryker, string husky) => ws.WriteAsync(".config/dotnet-tools.json", Tools(stryker, husky));

    private static string Tools(string stryker, string husky)
        => "{\"tools\":{\"dotnet-stryker\":{\"version\":\"" + stryker + "\"},\"husky\":{\"version\":\"" + husky + "\"}}}";

    private void ToolsOnBase(string stryker, string husky) => ws.Git.AtBase[".config/dotnet-tools.json"] = Tools(stryker, husky);

    [Fact]
    public async Task AChangedStrykerVersion_PlansTheFullMatrix()
    {
        ToolsOnBase("1.0.0", "1.0.0");
        await ToolsAsync("1.1.0", "1.0.0");

        var outcome = await ws.PlanAsync();

        outcome.Output.Should().Be(Full("the Stryker version changed: 1.0.0 -> 1.1.0") + "\n");
    }

    [Fact]
    public async Task AnotherToolsVersion_PlansNothing()
    {
        ToolsOnBase("1.0.0", "1.0.0");
        await ToolsAsync("1.0.0", "2.0.0");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task AStrykerVersionAddedSinceTheBase_PlansTheFullMatrix()
    {
        await ToolsAsync("1.0.0", "1.0.0");

        (await PlannedAsync()).Should().Be(Full("the Stryker version changed: none -> 1.0.0"));
    }

    [Fact]
    public async Task AStrykerVersionRemoved_PlansTheFullMatrix()
    {
        ToolsOnBase("1.0.0", "1.0.0");
        await ws.WriteAsync(".config/dotnet-tools.json", "not json");

        (await PlannedAsync()).Should().Be(Full("the Stryker version changed: 1.0.0 -> none"));
    }

    [Fact]
    public async Task All_PlansTheFullMatrix()
    {
        var outcome = await ws.PlanAsync("--all");

        outcome.Output.Should().Be(Full("asked for with --all") + "\n");
        outcome.Error.Should().Be("running every mutation target project: asked for with --all\n");
    }

    [Fact]
    public async Task APlan_DoesNotEscapeWhatJsonAllows()
    {
        await EditAsync("App/Ünïcode+'s.cs", "class X {}");

        (await PlannedAsync()).Should().Contain("\"**/App/Ünïcode+'s.cs\"");
    }

    // Shards

    private static string Lines(int count) => string.Concat(Enumerable.Repeat("// line\n", count));

    private Task WriteLinesAsync(string path, int count) => ws.WriteAsync($"src/{path}", Lines(count));

    private static string[] SplitApp(string reason)
        => [
            $$"""{"name":"App (1 of 2)","project":"App.csproj","args":["--project","App.csproj",{{exclusions}},"-m","!**/App/Foo.cs","-m","!**/App/Large.cs","-m","!**/App/Store.cs","-m","!**/App/Sub/Bar.cs"],"artifact":"mutation-part-App (1 of 2)","reason":"{{reason}}"}""",
            $$"""{"name":"App (2 of 2)","project":"App.csproj","args":["--project","App.csproj","-m","**/App/Foo.cs","-m","**/App/Large.cs","-m","**/App/Store.cs","-m","**/App/Sub/Bar.cs",{{exclusions}}],"artifact":"mutation-part-App (2 of 2)","reason":"{{reason}}","mutates":["App/Foo.cs","App/Large.cs","App/Store.cs","App/Sub/Bar.cs"]}""",
        ];

    [Fact]
    public async Task AWholeRunOverTheLimit_IsSplitIntoShardsOfWholeFiles_TheFirstTakingWhatNoOtherDoes()
    {
        await WriteLinesAsync("App/Big.cs", 3000);
        await WriteLinesAsync("App/Large.cs", 2000);
        await EditAsync("App/App.props", "<Project />");

        (await PlannedAsync()).Should().Be(Changed(SplitApp($"{unseen}: App/App.props")));
    }

    [Fact]
    public async Task AWholeRunAtTheLimit_StaysOneJob()
    {
        await WriteLinesAsync("App/Big.cs", 3000);
        await WriteLinesAsync("App/Large.cs", 996);
        await EditAsync("App/App.props", "<Project />");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/App.props")));
    }

    [Fact]
    public async Task WhatStrykerDoesNotMutate_DoesNotCountTowardsTheLimit()
    {
        await WriteLinesAsync("App/Migrations/Baseline.cs", 5000);
        await WriteLinesAsync("App/Program.cs", 5000);
        await WriteLinesAsync("App/strings.json", 5000);
        await EditAsync("App/App.props", "<Project />");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/App.props")));
    }

    [Fact]
    public async Task AFileThePlanDoesNotList_IsLeftToAWholeRunsFirstShard()
    {
        await WriteLinesAsync("Other/Big.cs", 3000);
        await WriteLinesAsync("Other/Large.cs", 2000);
        await WriteLinesAsync("Other/New.cs", 1000);
        ws.Git.Untracked.Add("src/Other/New.cs");
        await EditAsync("Other/Other.props", "<Project />");
        const string reason = $"{unseen}: Other/Other.props";

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"Other (1 of 2)","project":"Other.csproj","args":["--project","Other.csproj",{{exclusions}},"-m","!**/Other/Gadget.cs","-m","!**/Other/Large.cs"],"artifact":"mutation-part-Other (1 of 2)","reason":"{{reason}}"}""",
            $$"""{"name":"Other (2 of 2)","project":"Other.csproj","args":["--project","Other.csproj","-m","**/Other/Gadget.cs","-m","**/Other/Large.cs",{{exclusions}}],"artifact":"mutation-part-Other (2 of 2)","reason":"{{reason}}","mutates":["Other/Gadget.cs","Other/Large.cs"]}"""));
    }

    [Fact]
    public async Task AScopedRunOverTheLimit_IsSplit_EachShardNamingItsFiles()
    {
        await WriteLinesAsync("App/Unchanged.cs", 3000);
        await EditAsync("App/Big.cs", Lines(3000));
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/Large.cs", Lines(2000));
        await EditAsync("App/New.cs", Lines(4000));
        await EditAsync("App/Program.cs", Lines(4000));
        ws.Git.Untracked.Add("src/App/New.cs");
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        const string mergeBase = FakeMutationGit.MergeBase;

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"App (1 of 2)","project":"App.csproj","args":["--project","App.csproj","-m","**/App/Big.cs","-m","**/App/New.cs","-m","**/App/Program.cs",{{exclusions}}],"artifact":"mutation-part-App (1 of 2)","mutates":["App/Big.cs"]}""",
            $$"""{"name":"App (2 of 2)","project":"App.csproj","args":["--project","App.csproj","-m","**/App/Foo.cs","-m","**/App/Large.cs",{{exclusions}}],"artifact":"mutation-part-App (2 of 2)","mutates":["App/Foo.cs","App/Large.cs"]}""",
            $$"""{"name":"App (changed tests)","project":"App.csproj","args":["--project","App.csproj","--since:{{mergeBase}}",{{exclusions}},"-m","!**/App/Big.cs","-m","!**/App/Foo.cs","-m","!**/App/Large.cs","-m","!**/App/New.cs","-m","!**/App/Program.cs"],"artifact":"mutation-part-App (changed tests)"}"""));
    }

    [Fact]
    public async Task AScopedRunAtTheLimit_StaysOneJob_HoweverLargeItsProject()
    {
        await WriteLinesAsync("App/Unchanged.cs", 5000);
        await EditAsync("App/Big.cs", Lines(4000));

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Big.cs")));
    }

    [Fact]
    public async Task ASplitFullPlan_IsStillTheFullScope()
    {
        await WriteLinesAsync("App/Big.cs", 3000);
        await WriteLinesAsync("App/Large.cs", 2000);
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("Other/packages.lock.json", "{}");
        await EditAsync("Third/packages.lock.json", "{}");

        string[] entries =
        [
            .. SplitApp($"{unseen}: App/packages.lock.json"),
            Whole("Other", $"{unseen}: Other/packages.lock.json"),
            Whole("Third", $"{unseen}: Third/packages.lock.json"),
        ];
        (await PlannedAsync()).Should().Be($$"""{"scope":"full","projects":[{{string.Join(',', entries)}}]}""");
    }

    [Fact]
    public async Task ASplitRunOfSomeTargets_IsNotTheFullScope()
    {
        await WriteLinesAsync("App/Big.cs", 3000);
        await WriteLinesAsync("App/Large.cs", 2000);
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("Other/packages.lock.json", "{}");

        (await PlannedAsync()).Should().Be(Changed(
            [.. SplitApp($"{unseen}: App/packages.lock.json"), Whole("Other", $"{unseen}: Other/packages.lock.json")]));
    }

    [Fact]
    public async Task All_SplitsALargeTarget()
    {
        await WriteLinesAsync("Third/Big.cs", 3000);
        await WriteLinesAsync("Third/Large.cs", 2000);
        const string reason = "asked for with --all";

        (await ws.PlanAsync("--all")).Output.TrimEnd('\n').Should().Be(
            $$"""{"scope":"full","projects":[{{Whole("App", reason)}},{{Whole("Other", reason)}},"""
            + $$"""{"name":"Third (1 of 2)","project":"Third.csproj","args":["--project","Third.csproj",{{exclusions}},"-m","!**/Third/Large.cs"],"artifact":"mutation-part-Third (1 of 2)","reason":"{{reason}}"},"""
            + $$"""{"name":"Third (2 of 2)","project":"Third.csproj","args":["--project","Third.csproj","-m","**/Third/Large.cs",{{exclusions}}],"artifact":"mutation-part-Third (2 of 2)","reason":"{{reason}}","mutates":["Third/Large.cs"]}]}""");
    }

    [Fact]
    public async Task ALocalRun_IsNeverSplit()
    {
        await EditAsync("App/Big.cs", Lines(3000));
        await EditAsync("App/Large.cs", Lines(2000));
        string[] unsplit = ["--project", "App.csproj", "-m", "**/App/Big.cs", "-m", "**/App/Large.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"];

        (await ws.PrintAsync()).Lines.Should().Equal(unsplit);
        (await ws.RunAsync("--base", "base")).ExitCode.Should().Be(0);

        StrykerRuns.Should().ContainSingle().Which.Arguments.Should().Equal(unsplit);
    }

    // Runs

    private ScriptRun[] StrykerRuns => [.. ws.Runs.Where(run => run.Arguments is not null)];

    private ScriptRun UnitTestsOf(string? project) => new(ws.Root, null, null, false, project);

    private async Task<int> RunTwoProjectsAsync(int app, int other)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");
        ws.StrykerExitCodes["App.csproj"] = app;
        ws.StrykerExitCodes["Other.csproj"] = other;
        return (await ws.RunAsync("--base", "base")).ExitCode;
    }

    [Fact]
    public async Task ARun_RunsTheUnitTestsOfTheProjectsItMutatesFirstThenEachProject()
    {
        (await RunTwoProjectsAsync(0, 0)).Should().Be(0);

        ws.Runs.Should().SatisfyRespectively(
            appTests => appTests.Should().Be(UnitTestsOf("App")),
            otherTests => otherTests.Should().Be(UnitTestsOf("Other")),
            app => app.Arguments.Should().Equal(
                "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            other => other.Arguments.Should().Equal(
                "--project", "Other.csproj", "-m", "**/Other/Gadget.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"));
        StrykerRuns.Should().AllSatisfy(run => run.Root.Should().Be(ws.Root));
    }

    [Fact]
    public async Task EachRun_HasATemporaryDirectoryOfItsOwnThatIsRemovedAfterwards()
    {
        await RunTwoProjectsAsync(0, 0);

        var directories = StrykerRuns.Select(run => run.Temporary).ToList();
        directories.Should().OnlyHaveUniqueItems().And.HaveCount(2).And.NotContainNulls();
        directories.Select(Path.GetFileName).Should().Equal("App", "Other");
        directories.Select(directory => Path.GetFileName(Path.GetDirectoryName(directory))).Should()
            .AllSatisfy(name => name.Should().StartWith("mutation-changed."));
        directories.Should().AllSatisfy(directory => Path.GetDirectoryName(Path.GetDirectoryName(directory))
            .Should().Be(Path.GetFullPath(Path.GetTempPath()).TrimEnd('/')));
        StrykerRuns.Should().OnlyContain(run => run.TemporaryExisted);
        directories.Should().OnlyContain(directory => !Directory.Exists(Path.GetDirectoryName(directory)));
    }

    [Theory]
    [InlineData("tmp//x")]
    [InlineData("tmp//x/")]
    public async Task ATemporaryRootWithADoubledSlash_StillGivesEachRunItsOwnDirectoryAndRemovesThem(string root)
    {
        ws.TemporaryRoot = $"{ws.Root}/{root}";

        (await RunTwoProjectsAsync(0, 0)).Should().Be(0);

        var directories = StrykerRuns.Select(run => run.Temporary).ToList();
        directories.Should().HaveCount(2).And.NotContainNulls();
        directories.Should().AllSatisfy(directory => Path.GetDirectoryName(Path.GetDirectoryName(directory))
            .Should().Be($"{Path.GetFullPath(ws.Root)}/tmp/x"));
        StrykerRuns.Should().OnlyContain(run => run.TemporaryExisted);
        Directory.EnumerateFileSystemEntries(Path.Combine(ws.Root, "tmp", "x")).Should().BeEmpty();
    }

    [Fact]
    public async Task ARun_PrintsEachStepAndItsStatus()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.StrykerExitCodes["App.csproj"] = 2;

        var outcome = await ws.RunAsync("--base", "base");

        outcome.Output.Should().Be("== App: unit tests\n== App\n== App: exit 2\n");
    }

    [Theory]
    [InlineData(2, 0, 2)]
    [InlineData(1, 3, 3)]
    [InlineData(0, 0, 0)]
    public async Task TheWorstExitStatus_IsPassedThroughAndAFailedRunDoesNotStopTheNext(int app, int other, int worst)
    {
        (await RunTwoProjectsAsync(app, other)).Should().Be(worst);

        StrykerRuns.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("App")]
    [InlineData("Other")]
    public async Task FailingUnitTests_ExitOneWithNoStrykerRun_OnceEveryProjectsRan(string failing)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");
        ws.TestsExitCodes[failing] = 1;

        var outcome = await ws.RunAsync("--base", "base");

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().Be("== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run\n");
        ws.Runs.Should().Equal(UnitTestsOf("App"), UnitTestsOf("Other"));
    }

    [Fact]
    public async Task All_RunsEveryTargetProjectWhole()
    {
        var outcome = await ws.RunAsync("--all");

        outcome.ExitCode.Should().Be(0);
        outcome.Output.Should().StartWith("== unit tests\n== App\n");
        ws.Runs.Where(run => run.Arguments is null).Should().Equal(UnitTestsOf(null));
        StrykerRuns.Select(run => run.Arguments).Should().SatisfyRespectively(
            app => app.Should().Equal("--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            other => other.Should().Equal("--project", "Other.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            third => third.Should().Equal("--project", "Third.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"));
    }

    [Fact]
    public async Task AFullRunForAReason_RunsEveryTargetProjectWhole()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Directory.Build.props", "<Project />");

        await ws.RunAsync("--base", "base");

        StrykerRuns.Select(run => run.Arguments![1]).Should().Equal("App.csproj", "Other.csproj", "Third.csproj");
        StrykerRuns.Should().OnlyContain(run => !run.Arguments!.Contains("**/App/Foo.cs"));
        ws.Runs.Take(3).Should().Equal(UnitTestsOf("App"), UnitTestsOf("Other"), UnitTestsOf("Third"));
    }

    [Fact]
    public async Task ASignal_StopsTheRunWithTheSignalsCode()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        ws.StrykerFailure = new OperationCanceledException(stop.Token);
        await using var error = new StringWriter();

        var code = await Dispatched.RunAsync(
            "mutation-changed", ct => ws.StartAsync(["--base", "base"], TextWriter.Null, error, ct), error, stop.Token);

        code.Should().Be(Dispatched.SignalCode);
        error.ToString().Should().Be("mutation-changed: stopped by a signal\n");
        var temporary = StrykerRuns.Should().ContainSingle().Which.Temporary;
        temporary.Should().NotBeNull();
        Directory.Exists(Path.GetDirectoryName(temporary)).Should().BeFalse();
    }

    [Fact]
    public async Task AStrykerRunThatThrows_StillRemovesTheTemporaryDirectories()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        ws.StrykerFailure = new IOException("gone");

        var act = () => ws.RunAsync("--base", "base");

        await act.Should().ThrowAsync<IOException>();
        var temporary = StrykerRuns.Should().ContainSingle().Which.Temporary;
        temporary.Should().NotBeNull();
        Directory.Exists(Path.GetDirectoryName(temporary)).Should().BeFalse();
    }
}
