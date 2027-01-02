using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class MutationRetestTests : IAsyncLifetime
{
    private const string commit = "ea51e5";
    private const string instead = "; run scripts/mutation-changed.sh instead\n";
    private static readonly DateTimeOffset started = new(1999, 12, 31, 10, 0, 5, TimeSpan.Zero);
    private MutationWorkspace ws = null!;

    public async ValueTask InitializeAsync()
    {
        ws = await MutationWorkspace.CreateAsync();
        ws.Git.Since[commit] = [];
    }

    public ValueTask DisposeAsync() => ws.DisposeAsync();

    private static FileResult Killed(string file) => new(file, 3, 0, 0, 1, 0, 4);

    private static FileResult Survived(string file) => new(file, 3, 1, 0, 0, 0, 4);

    private static MutationStep Sweep(string project, int? exitCode, params FileResult[] results)
        => new(project, MutationStep.Mutation, null, [], "f00d", [], 0, [], results, exitCode, []);

    private static MutationStep UnitTests(int exitCode) => new("App", MutationStep.UnitTests, null, [], "f00d", [], 0, [], [], exitCode, []);

    private static MutationRun Run(params MutationStep[] steps)
        => new(
            MutationRun.Backend, started, "feature", commit, null, 60, 1, [UnitTests(0), .. steps], FakeMutationGit.MergeBase,
            Planned: [.. steps.Select(step => step.Project)]);

    /// <summary>A scoped run in which Foo.cs held a survivor and Bar.cs none.</summary>
    private static MutationRun WithSurvivor => Run(Sweep("App", 1, Survived("src/App/Foo.cs"), Killed("src/App/Sub/Bar.cs")));

    private static MutationRun Passed => Run(Sweep("App", 0, Killed("src/App/Foo.cs"))) with { ExitCode = 0 };

    private void Record(MutationRun run) => new RunStore(ws.Recorded.CommonDirectory).Save(run);

    private Task<Outcome> RetestAsync() => ws.RunAsync("--retest", "--base", "base");

    private void Change(params string[] paths) => ws.Git.Since[commit] = paths;

    private async Task RefusesAsync(string reason)
    {
        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(1);
        outcome.Error.Should().Be($"mutation-changed: cannot retest: {reason}{instead}");
        ws.Runs.Should().BeEmpty();
    }

    private IEnumerable<string> Mutated
        => ws.Runs.Where(run => run.Arguments is not null).SelectMany(run => run.Arguments!).Where(argument => argument.StartsWith("**/", StringComparison.Ordinal));

    private IEnumerable<string?> Tested => ws.Runs.Where(run => run.Arguments is null).Select(run => run.TestsOf);

    // What it retests

    [Fact]
    public async Task AFileThatHeldASurvivor_IsRetestedWhole_AndNothingElse()
    {
        Record(WithSurvivor);

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0, outcome.Error);
        ws.Runs.Select(run => run.TestsOf).Should().Equal("App", null);
        ws.Runs[1].Arguments.Should().Equal(
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
        outcome.Lines.TakeLast(3).Should().Equal(
            $"== a retest, not the scoped run: it rests on the scoped run started 1999-12-31 10:00:05 UTC at {commit}",
            "retested whole: src/App/Foo.cs",
            "nothing else of that run was measured again");
    }

    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(0, 1, 0, 0)]
    [InlineData(0, 0, 1, 0)]
    [InlineData(0, 0, 0, 1)]
    public async Task EveryKindOfUndetectedMutant_HasItsFileRetested(int survived, int uncovered, int errored, int pending)
    {
        Record(Run(Sweep("App", 1, new FileResult("src/App/Foo.cs", 1, survived, uncovered, 0, errored, 1, Pending: pending))));

        await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs");
    }

    [Fact]
    public async Task ASourceChangedSince_IsRetestedWhole_InItsProjectsRun()
    {
        Record(WithSurvivor);
        Change("src/App/Sub/Bar.cs", "src/Other/Gadget.cs");

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs", "**/App/Sub/Bar.cs", "**/Other/Gadget.cs");
        Tested.Should().Equal("App", "Other");
        outcome.Lines.Should().Contain("retested whole: src/App/Foo.cs src/App/Sub/Bar.cs src/Other/Gadget.cs");
    }

    [Fact]
    public async Task WhatWasUncommittedDuringTheRun_CountsAsChangedSince()
    {
        Record(Run(Sweep("App", 0, Killed("src/App/Foo.cs")) with { Uncommitted = ["src/App/Sub/Bar.cs"] }));

        await RetestAsync();

        Mutated.Should().Equal("**/App/Sub/Bar.cs");
    }

    [Fact]
    public async Task WhatWasUncommittedDuringTheUnitTests_CountsToo_InAProjectThatRunDidNotSweep()
    {
        Record(Passed with { Steps = [UnitTests(0) with { Uncommitted = ["src/Other/Gadget.cs"] }, .. Passed.Steps.Skip(1)] });

        await RetestAsync();

        Mutated.Should().Equal("**/Other/Gadget.cs");
    }

    [Fact]
    public async Task ADeletedSource_HasNothingToRetest_AndNoRunIsRecorded()
    {
        ws.Recorded.Environment.Remove("CI");
        Record(WithSurvivor);
        ws.Delete("src/App/Foo.cs");
        Change("src/App/Foo.cs");

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0);
        ws.Runs.Should().BeEmpty();
        outcome.Lines.Should().Contain("retested no file");
        ws.Recorded.Runs.Should().ContainSingle("only the earlier run is there");
    }

    [Fact]
    public async Task ChangesAreReadAmongTheFilesTheTargetsAreBuiltFrom()
    {
        Record(WithSurvivor);

        await RetestAsync();

        ws.Git.SincePathspecs.Should().Equal(
            ".config/dotnet-tools.json", "global.json", "scripts/stryker-sweep.sh", ":(glob)src/*", "src/App", "src/App.Tests.Unit", "src/Other", "src/Third");
    }

    // Changed tests

    [Fact]
    public async Task AChangedTestWhoseSubjectIsRetested_IsNotNamed()
    {
        Record(WithSurvivor);
        Change("src/App.Tests.Unit/FooTests.cs");

        (await RetestAsync()).Output.Should().NotContain("left out");
    }

    [Fact]
    public async Task AChangedTestWhoseSubjectIsNotRetested_RunsItsProjectsUnitTests_AndIsNamed()
    {
        Record(Run(Sweep("Other", 1, Survived("src/Other/Gadget.cs"))));
        Change("src/App.Tests.Unit/FooTests.cs", "src/App.Tests.Unit/NobodyTests.cs");

        var outcome = await RetestAsync();

        Tested.Should().Equal("App", "Other");
        Mutated.Should().Equal("**/Other/Gadget.cs");
        outcome.Lines[^1].Should().Be(
            "left out, changed tests whose subject was not retested: src/App.Tests.Unit/FooTests.cs src/App.Tests.Unit/NobodyTests.cs");
    }

    [Fact]
    public async Task ATestDeletedWithItsSubject_IsNamed_ThoughAnotherSourceSharesItsStem()
    {
        Record(WithSurvivor);
        Change("src/App/FooHttp.cs", "src/App.Tests.Unit/FooHttpTests.cs");

        (await RetestAsync()).Lines[^1].Should().EndWith(": src/App.Tests.Unit/FooHttpTests.cs");
    }

    [Fact]
    public async Task ADeletedFileOfAnotherProject_IsNoTestsSubject()
    {
        Record(WithSurvivor);
        Change("src/Other/FooHttp.cs", "src/App.Tests.Unit/FooHttpTests.cs");

        (await RetestAsync()).Output.Should().NotContain("left out");
    }

    // Changed test support

    [Theory]
    [InlineData("src/App.Tests.Unit/Helper.cs")]
    [InlineData("src/App.Tests.Unit/Fixtures/a.json")]
    [InlineData("docs/one.sql")]
    public async Task AChangedTestSupportFile_RunsItsProjectsUnitTests_AndAsksForTheScopedRun(string path)
    {
        await ws.WriteAsync("src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project><ItemGroup><None Include=\"..\\..\\docs\\*.sql\" /></ItemGroup></Project>");
        Record(Passed);
        Change(path);

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0);
        ws.Runs.Should().ContainSingle().Which.TestsOf.Should().Be("App");
        outcome.Lines.TakeLast(3).Should().Equal(
            "retested no file",
            "nothing else of that run was measured again",
            $"left out, changed test support: {path}; run scripts/mutation-changed.sh before landing");
    }

    private async Task UsedByTheirTestsAsync()
    {
        await ws.WriteAsync("src/App.Tests.Unit/Helper.cs", "class Helper {}");
        await ws.WriteAsync("src/App.Tests.Unit/Older.cs", "class Older {}");
        await ws.WriteAsync("src/App.Tests.Unit/FooTests.cs", "class FooTests { Helper h; }");
        await ws.WriteAsync("src/App.Tests.Unit/BarTests.cs", "class BarTests { Older o; }");
        await ws.WriteAsync("src/App.Tests.Unit/StoreTests.cs", "class StoreTests {}");
    }

    [Fact]
    public async Task ATestSupportFileChangedSince_IsNarrowed_AndNotLeftOut()
    {
        ws.Recorded.Environment.Remove("CI");
        await UsedByTheirTestsAsync();
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["StoreTests"]), ws.Killed("Store.cs", ["FooTests"]), ws.Killed("Sub/Bar.cs", ["BarTests"]))));
        Change("src/App.Tests.Unit/Helper.cs");

        var outcome = await RetestAsync();

        Tested.Should().Equal("App");
        Mutated.Should().Equal("**/App/Store.cs");
        outcome.Lines.TakeLast(5).Should().Equal(
            $"== a retest, not the scoped run: it rests on the scoped run started 1999-12-31 10:00:05 UTC at {commit}",
            "retested whole: src/App/Store.cs",
            "narrowed App.Tests.Unit/Helper.cs to the tests that use it: App.Tests.Unit/FooTests.cs",
            "App, only tests the changes reach kill a mutant of: App/Store.cs",
            "nothing else of that run was measured again");
        ws.Recorded.Runs[^1].Retest!.Support.Should().BeEmpty();
    }

    [Fact]
    public async Task ASupportFileChangedBefore_CountsWithOneChangedSince_ButNotAlone()
    {
        await UsedByTheirTestsAsync();
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["BarTests"]), ws.Killed("Store.cs", ["BarTests", "FooTests"]), ws.Killed("Sub/Bar.cs", ["StoreTests"]))));
        await ws.ChangeAsync("src/App.Tests.Unit/Older.cs", "class Older { int o; }");
        ws.Delete("src/App.Tests.Unit/GoneTests.cs");
        await ws.ChangeAsync("src/Lib.Tests.Unit/Kit.cs", "class Kit {}");
        Change("src/App.Tests.Unit/Helper.cs");

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Store.cs");
        outcome.Output.Should().NotContain("Older.cs");
    }

    [Fact]
    public async Task ATestChangedSince_CountsWithASupportFileChangedSince()
    {
        await UsedByTheirTestsAsync();
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["StoreTests"]), ws.Killed("Sub/Bar.cs", ["BarTests", "FooTests"]))));
        Change("src/App.Tests.Unit/Helper.cs", "src/App.Tests.Unit/BarTests.cs");

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Store.cs", "**/App/Sub/Bar.cs");
        outcome.Lines.Should().Contain("App, without a usable earlier result: App/Store.cs");
        outcome.Output.Should().NotContain("left out", "the changed test's subject is retested");
    }

    [Fact]
    public async Task ATestChangedSince_CountsWithASupportFileChangedBefore()
    {
        await UsedByTheirTestsAsync();
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["BarTests"]), ws.Killed("Store.cs", ["BarTests", "FooTests"]))));
        await ws.ChangeAsync("src/App.Tests.Unit/Older.cs", "class Older { int o; }");
        Change("src/App.Tests.Unit/FooTests.cs");

        var outcome = await RetestAsync();

        Mutated.Should().Equal(["**/App/Store.cs"], "the earlier run measured what the support file alone can weaken");
        outcome.Lines.Should().Contain("App, only tests the changes reach kill a mutant of: App/Store.cs");
        outcome.Output.Should().NotContain("without a usable earlier result");
        outcome.Lines[^1].Should().Be("left out, changed tests whose subject was not retested: src/App.Tests.Unit/FooTests.cs");
    }

    [Theory]
    [InlineData("class Older { int o; }")]
    [InlineData("global using static Older;")]
    public async Task ATestChangedSince_ThatWeakensNothingWithASupportFileChangedBefore_IsOnlyLeftOut(string older)
    {
        await UsedByTheirTestsAsync();
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["FooTests"]), ws.Killed("Store.cs", ["BarTests"]))));
        await ws.ChangeAsync("src/App.Tests.Unit/Older.cs", older);
        Change("src/App.Tests.Unit/FooTests.cs");

        var outcome = await RetestAsync();

        Mutated.Should().BeEmpty();
        outcome.Output.Should().NotContain("App, only").And.NotContain("narrowed").And.NotContain("changed test support");
    }

    [Fact]
    public async Task ASupportFileThatCannotBeNarrowed_IsLeftOutWithTheReason_AndSoIsOneThatIsNoSource()
    {
        await UsedByTheirTestsAsync();
        await ws.WriteAsync("src/App.Tests.Unit/Fixtures/a.json", "{}");
        Record(Passed);
        Change("src/App.Tests.Unit/Fixtures/a.json", "src/App.Tests.Unit/Helper.cs");

        var outcome = await RetestAsync();

        Mutated.Should().BeEmpty();
        outcome.Lines.TakeLast(4).Should().Equal(
            "retested no file",
            "test support of App not narrowed: no usable result of an earlier run is recorded for App",
            "nothing else of that run was measured again",
            "left out, changed test support: src/App.Tests.Unit/Fixtures/a.json src/App.Tests.Unit/Helper.cs; run scripts/mutation-changed.sh before landing");
    }

    [Fact]
    public async Task ASupportFileOtherTestsIncludeToo_IsLeftOut()
    {
        await UsedByTheirTestsAsync();
        await ws.WriteAsync("src/Other.Tests.Unit/Other.Tests.Unit.csproj", "<Project><ItemGroup><None Include=\"../App.Tests.Unit/Helper.cs\" /></ItemGroup></Project>");
        await ws.WriteAsync("src/Anichron.slnx", "<Solution><Project Path=\"App.Tests.Unit/App.Tests.Unit.csproj\" /><Project Path=\"Other.Tests.Unit/Other.Tests.Unit.csproj\" /></Solution>");
        Record(Run(Sweep("App", 0, ws.Killed("Foo.cs", ["FooTests"]))));
        Change("src/App.Tests.Unit/Helper.cs");

        (await RetestAsync()).Lines[^1].Should().StartWith("left out, changed test support: src/App.Tests.Unit/Helper.cs;");
    }

    [Fact]
    public async Task AFileWhoseNameDiffersInCaseFromAnInclude_IsNoTestSupport()
    {
        await ws.WriteAsync("src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project><ItemGroup><None Include=\"..\\..\\docs\\*.sql\" /></ItemGroup></Project>");
        Record(WithSurvivor);
        Change("docs/ONE.SQL");

        await RefusesAsync("the earlier results no longer hold: docs/ONE.SQL");
    }

    [Theory]
    [InlineData("global.json")]
    [InlineData("src/Directory.Packages.props")]
    [InlineData("src/App/App.csproj")]
    [InlineData("src/App/notes.txt")]
    [InlineData("src/App.Tests.Unit/App.Tests.Unit.csproj")]
    [InlineData("src/App.Tests.Unit/packages.lock.json")]
    [InlineData("src/Lib/Kit.cs")]
    [InlineData("src/Lib.Tests.Unit/KitTests.cs")]
    public Task AnythingElseChangedSince_IsRefused(string path)
    {
        Record(WithSurvivor);
        Change("src/App/Foo.cs", path);

        return RefusesAsync($"the earlier results no longer hold: {path}");
    }

    [Fact]
    public Task ASurvivorOutsideEveryTarget_IsRefused()
    {
        Record(Run(Sweep("App", 1, Survived("Generated.cs"))));

        return RefusesAsync("the earlier results no longer hold: Generated.cs");
    }

    // The outcome

    [Fact]
    public async Task ARetestThatFails_StillSaysWhatItWas_AfterItsRun()
    {
        Record(WithSurvivor);
        ws.StrykerExitCodes["App.csproj"] = 2;

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(2);
        outcome.Lines[^1].Should().Be("nothing else of that run was measured again");
        outcome.Lines[^4].Should().Be("== App: exit 2");
    }

    [Fact]
    public async Task FailingUnitTests_RetestNoFile()
    {
        Record(WithSurvivor);
        ws.TestsExitCodes["App"] = 1;

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(1);
        Mutated.Should().BeEmpty();
        outcome.Lines.Should().Contain("retested no file: unit tests failed");
    }

    [Fact]
    public async Task WithNoFileToRetest_FailingUnitTestsFailIt()
    {
        Record(Passed);
        Change("src/App.Tests.Unit/FooTests.cs");
        ws.TestsExitCodes["App"] = 1;

        (await RetestAsync()).ExitCode.Should().Be(1);
    }

    // The earlier run

    private const string none = "no usable earlier run of feature from this merge-base is recorded";

    [Fact]
    public Task WithoutARecordedRun_ItRefuses() => RefusesAsync(none);

    public static TheoryData<string> Unusable => ["ui", "branch", "base", "no base", "stopped", "tests", "only tests", "failed", "failed with kills", "failed beside", "not all planned", "only tests planned", "old plan", "old record", "old unit tests", "gone", "only weekly"];

    [Theory]
    [MemberData(nameof(Unusable))]
    public Task ARunThatCannotStandIn_IsPassedOver(string why)
    {
        Record(why switch
        {
            "ui" => WithSurvivor with { Stack = MutationRun.Ui },
            "branch" => WithSurvivor with { Branch = "other" },
            "base" => WithSurvivor with { MergeBase = "facade" },
            "no base" => WithSurvivor with { MergeBase = null },
            "stopped" => WithSurvivor with { ExitCode = null },
            "tests" => WithSurvivor with { Steps = [UnitTests(1)] },
            "only tests" => WithSurvivor with { Steps = [UnitTests(0)] },
            "failed" => Run(Sweep("App", 1)),
            "failed with kills" => Run(Sweep("App", 1, Killed("src/App/Foo.cs"))),
            "failed beside" => Run(Sweep("App", 1, Survived("src/App/Foo.cs")), Sweep("Other", 1)),
            "not all planned" => WithSurvivor with { Planned = ["App", "Other"] },
            "only tests planned" => WithSurvivor with { Steps = [UnitTests(0)], Planned = [] },
            "old plan" => WithSurvivor with { Planned = null },
            "old record" => Run(Sweep("App", 1, Survived("src/App/Foo.cs")) with { Uncommitted = null }),
            "old unit tests" => WithSurvivor with { Steps = [UnitTests(0) with { Uncommitted = null }, .. WithSurvivor.Steps.Skip(1)] },
            "only weekly" => Run(Sweep("Tooling", 1, Survived("src/Tooling/Hammer.cs"))),
            _ => WithSurvivor with { Commit = "90ne" },
        });

        return RefusesAsync(none);
    }

    [Fact]
    public async Task TheNewestUsableRun_IsTaken()
    {
        Record(Run(Sweep("Other", 1, Survived("src/Other/Gadget.cs"))) with { Started = started.AddMinutes(-1) });
        Record(WithSurvivor);
        Record(Run(Sweep("Third", 1)) with { Started = started.AddMinutes(1) });

        await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs");
    }

    [Fact]
    public Task ADetachedHead_HasNoEarlierRun()
    {
        Record(WithSurvivor with { Branch = null });
        ws.Recorded.Branch = null;

        return RefusesAsync("a detached HEAD has no branch to find an earlier run of");
    }

    [Fact]
    public async Task ABaseWithoutAMergeBase_IsAUsageError()
    {
        var outcome = await ws.RunAsync("--retest");

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: cannot find a merge-base with 'origin/master'; fetch it or pass --base <ref>\n");
    }

    [Theory]
    [InlineData("--all")]
    [InlineData("--weekly")]
    [InlineData("--print")]
    [InlineData("--matrix")]
    [InlineData("App/Foo.cs")]
    public async Task ItTakesOnlyABase(string argument)
    {
        var outcome = await ws.RunAsync("--retest", argument);

        outcome.ExitCode.Should().Be(2);
        outcome.Error.Should().Be("mutation-changed: --retest takes only --base\n");
    }

    // Weekly-only projects

    [Theory]
    [InlineData]
    [InlineData("src/Tooling.Tests.Unit/HammerTests.cs", "src/UI/view.tsx")]
    public async Task ABranchThatChangedOnlyAWeeklyOnlyProject_RetestsNothing_AndSaysWhy(params string[] others)
    {
        await ws.AddToolingAsync();
        foreach (var path in others.Append("src/Tooling/Hammer.cs"))
            await ws.ChangeAsync(path, "changed");

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0, outcome.Error);
        outcome.Lines.Should().Equal(
            MutationWorkspace.LeftOut + string.Join(' ', ((string[])["Tooling.Tests.Unit/HammerTests.cs"]).Where(_ => others.Length > 0).Append("Tooling/Hammer.cs")),
            "nothing to retest under src/ since base");
        ws.Runs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("src/Directory.Build.props")]
    [InlineData("src/App/Foo.cs")]
    [InlineData("src/Lib/Kit.cs")]
    [InlineData("src/UI/app.json")]
    [InlineData("global.json")]
    public async Task AChangeToWhatAnotherTargetReadsToo_StillNeedsAnEarlierRun(string path)
    {
        await ws.AddToolingAsync();
        await ws.WriteAsync("src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project><ItemGroup><None Include=\"../UI/app.json\" /></ItemGroup></Project>");
        await ws.ChangeAsync("src/Tooling/Hammer.cs", "changed");
        await ws.ChangeAsync(path, "changed");

        await RefusesAsync(none);
    }

    [Fact]
    public async Task AFileOnlyAWeeklyOnlyProjectsTestsInclude_IsNamed()
    {
        await ws.AddToolingAsync();
        await ws.ChangeAsync("src/UI/tooling.json", "{}");

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0, outcome.Error);
        outcome.Lines.Should().Equal(MutationWorkspace.LeftOut + "UI/tooling.json", "nothing to retest under src/ since base");
    }

    [Theory]
    [InlineData("Tooling/Hammer.cs")]
    [InlineData("UI/tooling.json")]
    public async Task ADeletedFileOnlyAWeeklyOnlyProjectReads_IsNamed(string path)
    {
        await ws.AddToolingAsync();
        await ws.WriteAsync($"src/{path}", "{}");
        ws.Delete($"src/{path}");

        var outcome = await RetestAsync();

        outcome.ExitCode.Should().Be(0, outcome.Error);
        outcome.Lines.Should().Equal(MutationWorkspace.LeftOut + path, "nothing to retest under src/ since base");
    }

    [Fact]
    public async Task ADeletedInputOfEveryRun_StillNeedsAnEarlierRun()
    {
        await ws.AddToolingAsync();
        await ws.ChangeAsync("src/Tooling/Hammer.cs", "changed");
        ws.Delete("global.json");

        await RefusesAsync(none);
    }

    [Fact]
    public async Task AFileAnotherTargetsTestsIncludeToo_IsNamedForTheWeeklyOnlyProject()
    {
        await ws.AddToolingAsync();
        await ws.WriteAsync("src/App.Tests.Unit/App.Tests.Unit.csproj", "<Project><ItemGroup><None Include=\"../UI/tooling.json\" /></ItemGroup></Project>");
        await ws.ChangeAsync("src/UI/tooling.json", "{}");
        Record(WithSurvivor);

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs");
        outcome.Lines[^1].Should().Be(MutationWorkspace.LeftOut + "UI/tooling.json");
    }

    [Fact]
    public async Task ARecordedSurvivorOfAnotherTarget_IsRetested_ThoughTheBranchChangedOnlyAWeeklyOnlyProject()
    {
        await ws.AddToolingAsync();
        await ws.ChangeAsync("src/Tooling/Hammer.cs", "changed");
        Record(WithSurvivor);

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs");
        outcome.Lines[^1].Should().Be(MutationWorkspace.LeftOut + "Tooling/Hammer.cs");
    }

    [Fact]
    public async Task ASurvivorInAWeeklyOnlyProject_IsNamed_AndNotRetested()
    {
        await ws.AddToolingAsync();
        await ws.ChangeAsync("src/Tooling/Anvil.cs", "class Anvil {}");
        await ws.ChangeAsync("src/App/Foo.cs", "class Foo { int x; }");
        Record(Run(Sweep("App", 1, Survived("src/App/Foo.cs")), Sweep("Tooling", 1, Survived("src/Tooling/Hammer.cs"))));

        var outcome = await RetestAsync();

        Mutated.Should().Equal("**/App/Foo.cs");
        Tested.Should().Equal("App");
        outcome.Lines[^1].Should().Be(MutationWorkspace.LeftOut + "Tooling/Anvil.cs Tooling/Hammer.cs");
    }

    [Fact]
    public async Task WithNoFileToRetest_AWeeklyOnlyProjectsSurvivorIsStillNamed()
    {
        await ws.AddToolingAsync();
        Record(Run(Sweep("App", 0, Killed("src/App/Foo.cs")), Sweep("Tooling", 1, Survived("src/Tooling/Hammer.cs"))));

        var outcome = await RetestAsync();

        ws.Runs.Should().BeEmpty();
        outcome.Lines[^1].Should().Be(MutationWorkspace.LeftOut + "Tooling/Hammer.cs");
    }

    // The chain

    private static RetestOf Began(string[] tests, string[] support) => new(started.AddHours(-1), "5c09ed", tests, support);

    [Fact]
    public async Task ARetest_IsRecordedWithTheScopedRunItRestsOnAndWhatItLeftOut()
    {
        ws.Recorded.Environment.Remove("CI");
        Record(WithSurvivor);
        Change("src/App.Tests.Unit/BarTests.cs", "src/App.Tests.Unit/Helper.cs");

        await RetestAsync();

        var run = ws.Recorded.Runs[^1];
        run.MergeBase.Should().Be(FakeMutationGit.MergeBase);
        run.Steps.Select(step => step.Kind).Should().Equal("unit tests", "mutation");
        run.Steps[1].Files.Should().Equal("src/App/Foo.cs");
        run.Retest.Should().BeEquivalentTo(new RetestOf(started, commit, ["src/App.Tests.Unit/BarTests.cs"], ["src/App.Tests.Unit/Helper.cs"]));
    }

    [Fact]
    public async Task ACarriedTestWhoseSubjectWasDeletedBefore_StaysNamed_ThoughAnotherSourceSharesItsStem()
    {
        Record(WithSurvivor with { Retest = Began(["src/App.Tests.Unit/FooHttpTests.cs"], []) });
        ws.Delete("src/App/FooHttp.cs");

        (await RetestAsync()).Lines[^1].Should().EndWith(": src/App.Tests.Unit/FooHttpTests.cs");
    }

    [Fact]
    public async Task ARetestOfARetest_NamesTheScopedRun_AndCarriesWhatWasLeftOut()
    {
        Record(WithSurvivor with
        {
            Retest = Began(["src/App.Tests.Unit/BarTests.cs", "src/App.Tests.Unit/FooTests.cs"], ["src/App.Tests.Unit/Old.cs"]),
        });
        Change("src/App.Tests.Unit/Helper.cs");

        var outcome = await RetestAsync();

        outcome.Lines.TakeLast(5).Should().Equal(
            "== a retest, not the scoped run: it rests on the scoped run started 1999-12-31 09:00:05 UTC at 5c09ed",
            "retested whole: src/App/Foo.cs",
            "nothing else of that run was measured again",
            "left out, changed tests whose subject was not retested: src/App.Tests.Unit/BarTests.cs",
            "left out, changed test support: src/App.Tests.Unit/Helper.cs src/App.Tests.Unit/Old.cs; run scripts/mutation-changed.sh before landing");
    }
}
