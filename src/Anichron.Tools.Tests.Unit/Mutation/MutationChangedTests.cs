namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationChangedTests : IAsyncLifetime
{
    private const string unseen = "changed beyond what a scoped run sees";
    private const string exclusions = "\"-m\",\"!**/Migrations/**\",\"-m\",\"!**/App/Program.cs\"";
    private const string nothing = """{"scope":"changed","projects":[]}""";
    private MutationRepositories repo = null!;

    public async ValueTask InitializeAsync() => repo = await MutationRepositories.CreateAsync();

    public ValueTask DisposeAsync()
    {
        repo.Dispose();
        return ValueTask.CompletedTask;
    }

    private static string Whole(string project, string reason)
        => $$"""{"name":"{{project}}","project":"{{project}}.csproj","args":["--project","{{project}}.csproj"],"reason":"{{reason}}"}""";

    private static string Scoped(string project, params string[] files)
        => $$"""{"name":"{{project}}","project":"{{project}}.csproj","args":["--project","{{project}}.csproj",{{string.Concat(files.Select(file => $"\"-m\",\"**/{file}\","))}}{{exclusions}}]}""";

    private static string Full(string reason)
        => $$"""{"scope":"full","projects":[{{Whole("App", reason)}},{{Whole("Other", reason)}},{{Whole("Third", reason)}}]}""";

    private static string Changed(params string[] entries) => $$"""{"scope":"changed","projects":[{{string.Join(',', entries)}}]}""";

    private Task EditAsync(string path, string content) => repo.WriteAsync($"src/{path}", content);

    private async Task<string> PlannedAsync()
    {
        var outcome = await repo.PlanAsync();
        outcome.ExitCode.Should().Be(0, outcome.Error);
        return outcome.Output.TrimEnd('\n');
    }

    // Selection

    [Fact]
    public async Task NoChanges_SaysSoAndExitsZero()
    {
        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Output.Should().Be("nothing changed under src/ since base; nothing to mutate\n");
        repo.TargetListings.Should().Be(0, "nothing asks which projects are targets");
    }

    [Fact]
    public async Task ACommittedProductionChange_IsMutatedWithTheConfigExclusions()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await repo.CommitAsync();

        (await repo.PrintAsync()).Lines.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task StagedUnstagedAndUntrackedChanges_AreMutated()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await repo.GitAsync("add", "src/App/Foo.cs");
        await EditAsync("App/Sub/Bar.cs", "class Bar { int y; }");
        await EditAsync("App/Baz.cs", "class Baz {}");

        (await repo.PrintAsync()).Lines.Should().ContainInConsecutiveOrder(
            "-m", "**/App/Baz.cs", "-m", "**/App/Foo.cs", "-m", "**/App/Sub/Bar.cs");
    }

    [Theory]
    [InlineData("FooTests", "App/Foo.cs")]
    [InlineData("FooHttpTests", "App/Foo.cs")]
    [InlineData("EfStoreTests", "App/Store.cs")]
    public async Task ATestChange_MutatesTheSourceItNames(string test, string source)
    {
        await EditAsync($"App.Tests.Unit/{test}.cs", $"class {test} {{ int t; }}");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().ContainInConsecutiveOrder("-m", $"**/{source}");
    }

    [Fact]
    public async Task TestsOfNoProductionProject_AreNamedAndDoNotFailTheRun()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Rules.Tests.Unit/RulesTests.cs", "class RulesTests { int t; }");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().HaveElementAt(0, "not mutated (tests of no mutation target project): Rules.Tests.Unit/RulesTests.cs");
    }

    [Fact]
    public async Task ADeletedFile_IsNotMutatedAndRunsItsProjectWhole()
    {
        await repo.GitAsync("rm", "-q", "src/App/Sub/Bar.cs");
        await repo.CommitAsync();

        (await repo.PrintAsync()).Lines.Should().Equal(
            $"running App whole: {unseen}: App/Sub/Bar.cs",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task ChangesOutsideSrcAlone_MeanNothingToMutate()
    {
        await repo.WriteAsync("docs/notes.md", "notes 2");
        await repo.CommitAsync();

        (await repo.PrintAsync()).Output.Should().StartWith("nothing changed");
    }

    [Fact]
    public async Task ALockFileChangeAlone_RunsOnlyItsProjectWhole()
    {
        await EditAsync("App/packages.lock.json", "{}");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().Equal(
            $"running App whole: {unseen}: App/packages.lock.json",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task ASharedBuildInput_RunsEveryTargetProject()
    {
        await EditAsync("Directory.Build.props", "<Project />");

        var outcome = await repo.PrintAsync();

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
        await EditAsync("App.Tests.Unit/Helper.cs", "class Helper { int h; }");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Output.Should().BeEmpty();
        outcome.Error.Should().Be(
            "changed test files that name no single source file:\n  App.Tests.Unit/Helper.cs\n  App.Tests.Unit/OrphanTests.cs\n"
            + "pass the source files they cover, relative to src/, e.g.\n"
            + "  scripts/mutation-changed.sh Anichron.API/Endpoints/AdminUserEndpoints.cs\n");
    }

    [Theory]
    [InlineData("App/Sub/Bar.cs")]
    [InlineData("src/App/Sub/Bar.cs")]
    public async Task ExplicitSourceFiles_AreMutatedAndAcknowledgeTheUnmappedTests(string file)
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");

        var outcome = await repo.PrintAsync(file);

        outcome.ExitCode.Should().Be(0);
        outcome.Error.Should().Be("changed test files that name no single source file:\n  App.Tests.Unit/OrphanTests.cs\n");
        outcome.Lines.Should().ContainInConsecutiveOrder("-m", "**/App/Sub/Bar.cs");
    }

    [Fact]
    public async Task AnExplicitFileThatDoesNotExist_IsRefused()
    {
        var outcome = await repo.PrintAsync("App/Missing.cs");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("explicit source file not found under src/: App/Missing.cs\n");
    }

    [Fact]
    public async Task AStemThatCannotBeShortened_EndsTheSearchAsUnmapped()
    {
        await EditAsync("App.Tests.Unit/lowerTests.cs", "class lowerTests {}");
        await EditAsync("App.Tests.Unit/Odd_Tests.cs", "class Odd_Tests {}");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().Contain("  App.Tests.Unit/Odd_Tests.cs\n  App.Tests.Unit/lowerTests.cs\n");
    }

    // Arguments

    [Fact]
    public async Task AnUnknownBase_IsRefused()
    {
        var outcome = await repo.RunAsync("--base", "no-such-ref", "--print");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("cannot find a merge-base with 'no-such-ref'; fetch it or pass --base <ref>\n");
    }

    [Fact]
    public async Task TheBaseDefaultsToOriginMaster()
        => (await repo.RunAsync("--print")).Error.Should().Contain("'origin/master'");

    [Theory]
    [InlineData("--print")]
    [InlineData("App/Foo.cs")]
    public async Task AllWithPrintOrSourceFiles_IsAUsageError(string argument)
    {
        var outcome = await repo.RunAsync("--all", argument);

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("--all takes neither --print nor source files\n");
        repo.Attached.Should().BeEmpty();
    }

    [Fact]
    public async Task OutsideARepository_IsRefused()
    {
        var elsewhere = Directory.CreateTempSubdirectory("not-a-repository-");
        try
        {
            await using var error = new StringWriter();
            var code = await new Anichron.Tools.Mutation.MutationChanged(repo, elsewhere.FullName, TextWriter.Null, error)
                .RunAsync([], TestContext.Current.CancellationToken);

            code.Should().Be(2);
            error.ToString().Should().Be($"not in a git repository: {elsewhere.FullName}\n");
        }
        finally
        {
            elsewhere.Delete();
        }
    }

    // Projects

    [Fact]
    public async Task EachChangedProject_GetsARunOfItsOwn()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await repo.PrintAsync()).Lines.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs",
            "--project", "Other.csproj", "-m", "**/Other/Gadget.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task AFileInAnOptedOutProject_IsNamedAndNotMutated()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines[0].Should().Be("not mutated (in no mutation target project): Lib/Kit.cs");
        outcome.Lines.Should().NotContain("**/Lib/Kit.cs");
    }

    [Fact]
    public async Task OnlyFilesOutsideTheTargets_MeanNothingToMutate()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(0);
        outcome.Lines.Should().Equal(
            "not mutated (in no mutation target project): Lib/Kit.cs",
            "no changed file is in a mutation target project; nothing to mutate");
    }

    [Fact]
    public async Task FailingToListTheTargets_ExitsTwo()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        repo.TargetsExitCode = 2;

        var outcome = await repo.PrintAsync();

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("cannot evaluate\n");
    }

    [Fact]
    public async Task NoTargets_ExitsTwo()
    {
        repo.Targets = "";

        var outcome = await repo.RunAsync("--all", "--matrix");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().EndWith("scripts/mutation-targets.sh listed no projects\n");
    }

    [Fact]
    public async Task TheTargets_AreListedOnce()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/packages.lock.json", "{}");
        await EditAsync("App.Tests.Unit/FooTests.cs", "class FooTests { int t; }");

        await repo.PrintAsync();

        repo.TargetListings.Should().Be(1);
    }

    // The plan

    [Fact]
    public async Task NoBackendChange_PlansNothing()
    {
        await EditAsync("Anichron.UI/a.ts", "x");
        await repo.WriteAsync("docs/notes.md", "more");

        var outcome = await repo.PlanAsync();

        outcome.Output.Should().Be(nothing + "\n");
        outcome.Error.Should().Be("nothing changed under src/ since base; nothing to mutate\n");
    }

    [Fact]
    public async Task ChangedSources_PlanOneScopedRunPerProject()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Foo.cs"), Scoped("Other", "Other/Gadget.cs")));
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
        var mergeBase = await repo.GitAsync("rev-parse", "base");

        (await PlannedAsync()).Should().Be(Changed(
            $$"""{"name":"App (changed tests)","project":"App.csproj","args":["--project","App.csproj","--since:{{mergeBase}}",{{exclusions}}]}"""));
    }

    [Fact]
    public async Task TheSinceRun_LeavesTheChangedSourcesToTheScopedRun()
    {
        await EditAsync("App.Tests.Unit/OrphanTests.cs", "class OrphanTests { int t; }");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        var mergeBase = await repo.GitAsync("rev-parse", "base");

        (await PlannedAsync()).Should().Be(Changed(
            Scoped("App", "App/Foo.cs"),
            $$"""{"name":"App (changed tests)","project":"App.csproj","args":["--project","App.csproj","--since:{{mergeBase}}",{{exclusions}},"-m","!**/App/Foo.cs"]}"""));
    }

    [Theory]
    [InlineData("Lib.Tests.Unit/OrphanTests.cs", "class OrphanTests {}")]
    [InlineData("Lib.Tests.Unit/KitTests.cs", "class KitTests {}")]
    [InlineData("Lib.Tests.Unit/Fake.cs", "class Fake {}")]
    public async Task ATestOfAProjectThatIsNoTarget_PlansNothingAndIsNamed(string path, string content)
    {
        await EditAsync(path, content);

        var outcome = await repo.PlanAsync();

        outcome.Output.Should().Be(nothing + "\n");
        outcome.Error.Should().StartWith($"not mutated (tests of no mutation target project): {path}\n");
    }

    [Theory]
    [InlineData("stryker-config.json", "{\"stryker-config\": {\"mutate\": []}}")]
    [InlineData("Directory.Build.props", "<Project />")]
    [InlineData(".editorconfig", "root = true")]
    [InlineData("Anichron.slnx", "<Solution />")]
    [InlineData("Directory.Build.targets", "<Project />")]
    public async Task AChangedRootBuildInput_PlansTheFullMatrix(string path, string content)
    {
        await EditAsync(path, content);

        var outcome = await repo.PlanAsync();

        var reason = $"a shared build input changed: {path}";
        outcome.Output.Should().Be(Full(reason).Replace("\"-m\",\"!**/Migrations/**\",\"-m\",\"!**/App/Program.cs\"", "", StringComparison.Ordinal) + "\n");
        outcome.Error.Should().Be($"running every mutation target project: {reason}\n");
    }

    [Fact]
    public async Task AChangedNonCSharpFile_PlansItsProjectWholeAndOnlyIt()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("App/App.props", "<Project />");

        var outcome = await repo.PlanAsync();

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

    [Fact]
    public async Task ADeletedCSharpFile_PlansItsProjectWhole()
    {
        await repo.GitAsync("rm", "-q", "src/App/Sub/Bar.cs");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/Sub/Bar.cs")));
    }

    [Fact]
    public async Task ACSharpFileMovedBetweenProjects_PlansTheOldOneWholeAndTheNewOneScoped()
    {
        await repo.GitAsync("mv", "src/App/Sub/Bar.cs", "src/Other/Bar.cs");
        await repo.CommitAsync();

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App/Sub/Bar.cs"), Scoped("Other", "Other/Bar.cs")));
    }

    [Fact]
    public async Task AVersionBump_PlansWholeTheProjectsWhoseLockFilesChanged()
    {
        await repo.PackagesAsync("1.1.0", "Version=\"2.0.0\"");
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
        await repo.PackagesAsync("1.1.0", "Version=\"2.1.0\"");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Theory]
    [InlineData("1.0.0", "Version=\"2.0.0\" PrivateAssets=\"all\"")]
    [InlineData("1.0.0", "Version=\"2.0.0\" />\n    <PackageVersion Include=\"Gamma\" Version=\"3.0.0\"")]
    public async Task ACentralPackageChangeBeyondVersions_PlansTheFullMatrix(string alpha, string beta)
    {
        await repo.PackagesAsync(alpha, beta);

        (await repo.PlanAsync()).Error.Should().Be(
            "running every mutation target project: a central package change beyond versions: Directory.Packages.props\n");
    }

    [Fact]
    public async Task ACentralPackageFileAddedSinceTheBase_PlansTheFullMatrix()
    {
        await repo.GitAsync("rm", "-q", "src/Directory.Packages.props");
        await repo.CommitAsync();
        await repo.GitAsync("branch", "-f", "base");
        await repo.PackagesAsync("1.0.0", "Version=\"2.0.0\"");

        (await repo.PlanAsync()).Error.Should().Contain("a central package change beyond versions");
    }

    [Fact]
    public async Task ADeletedCentralPackageFile_PlansTheFullMatrix()
    {
        await repo.GitAsync("rm", "-q", "src/Directory.Packages.props");

        (await repo.PlanAsync()).Error.Should().Contain("a central package change beyond versions");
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

        (await repo.PlanAsync()).Error.Should().Be(
            "running every mutation target project: changed outside every mutation target project: Lib/Lib.props\n");
    }

    [Fact]
    public async Task ABumpReachingAProjectThatIsNoTarget_PlansWholeOnlyTheTargetsWhoseLockFilesChanged()
    {
        await repo.PackagesAsync("1.1.0", "Version=\"2.0.0\"");
        await EditAsync("Lib/packages.lock.json", "{}");
        await EditAsync("App.Tests.Unit/packages.lock.json", "{}");

        (await PlannedAsync()).Should().Be(Changed(Whole("App", $"{unseen}: App.Tests.Unit/packages.lock.json")));
    }

    [Fact]
    public async Task AChangedTestDouble_PlansTheFullMatrix()
    {
        await EditAsync("App.Tests.Unit/Helper.cs", "class Helper { int h; }");

        (await PlannedAsync()).Should().Be(
            Full("changed test files that name no single source file: App.Tests.Unit/Helper.cs"));
    }

    [Fact]
    public async Task AChangeOutsideEveryTarget_PlansTheFullMatrix()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");

        var outcome = await repo.PlanAsync();

        outcome.Output.Should().Be(Full("changed outside every mutation target project: Lib/Kit.cs") + "\n");
        outcome.Error.Should().Be("running every mutation target project: changed outside every mutation target project: Lib/Kit.cs\n");
    }

    [Fact]
    public async Task SeveralReasons_AreJoined()
    {
        await EditAsync("Lib/Kit.cs", "class Kit { int k; }");
        await EditAsync("Directory.Build.props", "<Project />");
        await EditAsync(".editorconfig", "root = true");

        (await repo.PlanAsync()).Error.Should().Be(
            "running every mutation target project: a shared build input changed: .editorconfig Directory.Build.props; "
            + "changed outside every mutation target project: Lib/Kit.cs\n");
    }

    [Fact]
    public async Task PathsNoStrykerRunReads_PlanNothing()
    {
        await EditAsync("Anichron.Tests.Integration/Video/VideoTests.cs", "class VideoTests {}");
        await EditAsync("Anichron.Tests.Integration/Anichron.Tests.Integration.csproj", "<Project />");
        await EditAsync("Anichron.Tests.Integration/Video/Fixtures/clip.mov", "x");
        await EditAsync("App.Tests.Unit/Fixtures/photo.jpg", "x");
        await EditAsync("Anichron.Architecture.Tests.Unit/Helper.cs", "class Helper {}");
        await EditAsync("Anichron.Architecture.Tests.Unit/architecture-exceptions.json", "{}");
        await EditAsync("docker-compose.yml", "services: {}");
        await EditAsync("docker-compose.device.yml", "services: {}");
        await EditAsync("docker-compose.device.env", "A=1");
        await EditAsync(".env.example", "A=1");
        await EditAsync(".dockerignore", "bin");
        await EditAsync("Anichron.Worker/Dockerfile", "FROM scratch");
        await EditAsync("coverlet.mtp.appsettings.json", "{}");
        await EditAsync("Anichron.API/Anichron.API.http", "GET /");

        (await PlannedAsync()).Should().Be(nothing);
    }

    [Fact]
    public async Task AnUnreadPathBesideASourceChange_KeepsTheScopedPlan()
    {
        await EditAsync("Anichron.Tests.Integration/VideoTests.cs", "class VideoTests {}");
        await EditAsync("App/Foo.cs", "class Foo { int x; }");

        (await PlannedAsync()).Should().Be(Changed(Scoped("App", "App/Foo.cs")));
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

    private Task ToolsAsync(string stryker, string husky)
        => repo.WriteAsync(".config/dotnet-tools.json", "{\"tools\":{\"dotnet-stryker\":{\"version\":\"" + stryker + "\"},\"husky\":{\"version\":\"" + husky + "\"}}}");

    private async Task ToolsOnBaseAsync(string stryker, string husky)
    {
        await repo.GitAsync("checkout", "-q", "base");
        await ToolsAsync(stryker, husky);
        await repo.CommitAsync();
        await repo.GitAsync("checkout", "-q", "-B", "work");
    }

    [Fact]
    public async Task AChangedStrykerVersion_PlansTheFullMatrix()
    {
        await ToolsOnBaseAsync("1.0.0", "1.0.0");
        await ToolsAsync("1.1.0", "1.0.0");

        var outcome = await repo.PlanAsync();

        outcome.Output.Should().Be(Full("the Stryker version changed: 1.0.0 -> 1.1.0") + "\n");
    }

    [Fact]
    public async Task AnotherToolsVersion_PlansNothing()
    {
        await ToolsOnBaseAsync("1.0.0", "1.0.0");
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
        await ToolsOnBaseAsync("1.0.0", "1.0.0");
        await repo.WriteAsync(".config/dotnet-tools.json", "not json");

        (await PlannedAsync()).Should().Be(Full("the Stryker version changed: 1.0.0 -> none"));
    }

    [Fact]
    public async Task All_PlansTheFullMatrix()
    {
        var outcome = await repo.PlanAsync("--all");

        outcome.Output.Should().Be(Full("asked for with --all") + "\n");
        outcome.Error.Should().Be("running every mutation target project: asked for with --all\n");
    }

    [Fact]
    public async Task APlan_DoesNotEscapeWhatJsonAllows()
    {
        await EditAsync("App/Ünïcode+'s.cs", "class X {}");

        (await PlannedAsync()).Should().Contain("\"**/App/Ünïcode+'s.cs\"");
    }

    // Runs

    private AttachedRun[] StrykerRuns => [.. repo.Attached.Skip(1)];

    private async Task<int> RunTwoProjectsAsync(int app, int other)
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Other/Gadget.cs", "class Gadget { int g; }");
        repo.StrykerExitCodes["App.csproj"] = app;
        repo.StrykerExitCodes["Other.csproj"] = other;
        return (await repo.RunAsync("--base", "base")).ExitCode;
    }

    [Fact]
    public async Task ARun_RunsTheUnitTestsFirstThenEachProjectUnderTheHeavyLock()
    {
        (await RunTwoProjectsAsync(0, 0)).Should().Be(0);

        var withLock = Path.Combine(repo.Scripts, "with-lock.sh");
        var sweep = Path.Combine(repo.Scripts, "stryker-sweep.sh");
        repo.Attached.Should().SatisfyRespectively(
            tests =>
            {
                tests.Should().Be(tests with { FileName = withLock, WorkingDirectory = repo.Src, Temporary = null });
                tests.Arguments.Should().Equal("heavy", "dotnet", "test", "--solution", "Anichron.slnx");
            },
            app => app.Arguments.Should().Equal(
                "heavy", sweep, "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            other => other.Arguments.Should().Equal(
                "heavy", sweep, "--project", "Other.csproj", "-m", "**/Other/Gadget.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"));
        StrykerRuns.Should().AllSatisfy(run => run.Should().Match<AttachedRun>(r => r.FileName == withLock && r.WorkingDirectory == repo.Src));
    }

    [Fact]
    public async Task EachRun_HasATemporaryDirectoryOfItsOwnThatIsRemovedAfterwards()
    {
        await RunTwoProjectsAsync(0, 0);

        var directories = StrykerRuns.Select(run => run.Temporary).ToList();
        directories.Should().OnlyHaveUniqueItems().And.HaveCount(2).And.NotContainNulls();
        directories.Select(Path.GetFileName).Should().Equal("App", "Other");
        directories.Should().AllSatisfy(directory => Path.GetDirectoryName(Path.GetDirectoryName(directory))
            .Should().Be(Path.GetTempPath().TrimEnd('/')));
        StrykerRuns.Should().OnlyContain(run => run.TemporaryExisted);
        directories.Should().OnlyContain(directory => !Directory.Exists(Path.GetDirectoryName(directory)));
    }

    [Fact]
    public async Task ARun_PrintsEachStepAndItsStatus()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        repo.StrykerExitCodes["App.csproj"] = 2;

        var outcome = await repo.RunAsync("--base", "base");

        outcome.Output.Should().Be("== unit tests\n== App\n== App: exit 2\n");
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

    [Fact]
    public async Task FailingUnitTests_ExitOneWithNoStrykerRun()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        repo.TestsExitCode = 1;

        var outcome = await repo.RunAsync("--base", "base");

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().Be("== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run\n");
        repo.Attached.Should().ContainSingle();
    }

    [Fact]
    public async Task All_RunsEveryTargetProjectWhole()
    {
        var outcome = await repo.RunAsync("--all");

        outcome.ExitCode.Should().Be(0);
        StrykerRuns.Select(run => run.Arguments.Skip(2)).Should().SatisfyRespectively(
            app => app.Should().Equal("--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            other => other.Should().Equal("--project", "Other.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"),
            third => third.Should().Equal("--project", "Third.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs"));
    }

    [Fact]
    public async Task AFullRunForAReason_RunsEveryTargetProjectWhole()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        await EditAsync("Directory.Build.props", "<Project />");

        await repo.RunAsync("--base", "base");

        StrykerRuns.Select(run => run.Arguments[3]).Should().Equal("App.csproj", "Other.csproj", "Third.csproj");
        StrykerRuns.Should().OnlyContain(run => !run.Arguments.Contains("**/App/Foo.cs"));
    }

    [Fact]
    public async Task ASignal_StopsTheRunWithExitOne()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await using var error = new StringWriter();

        var code = await new Anichron.Tools.Mutation.MutationChanged(repo, repo.Src, TextWriter.Null, error)
            .RunAsync(["--base", "base"], stop.Token);

        code.Should().Be(1);
        error.ToString().Should().Be("stopped by a signal\n");
    }

    [Fact]
    public async Task AStrykerRunThatThrows_StillRemovesTheTemporaryDirectories()
    {
        await EditAsync("App/Foo.cs", "class Foo { int x; }");
        repo.AttachedFailure = new IOException("gone");

        var act = () => repo.RunAsync("--base", "base");

        await act.Should().ThrowAsync<IOException>();
        var temporary = StrykerRuns.Should().ContainSingle().Which.Temporary;
        temporary.Should().NotBeNull();
        Directory.Exists(Path.GetDirectoryName(temporary)).Should().BeFalse();
    }
}
