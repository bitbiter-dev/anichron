using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class SupportNarrowingTests : IAsyncLifetime
{
    private const string unseen = "running App whole: changed beyond what a scoped run sees: ";
    private MutationWorkspace ws = null!;

    public async ValueTask InitializeAsync()
    {
        ws = await MutationWorkspace.CreateAsync();
        await TestAsync("FooTests", "class FooTests { Helper h; }");
        await TestAsync("BarTests", "class BarTests { Other o; }");
        await TestAsync("StoreTests", "class StoreTests {}");
        await TestAsync("Other", "class Other {}");
    }

    public ValueTask DisposeAsync() => ws.DisposeAsync();

    private Task TestAsync(string name, string text) => ws.WriteAsync($"src/App.Tests.Unit/{name}.cs", text);

    private Task ChangeAsync(string name, string text) => ws.ChangeAsync($"src/App.Tests.Unit/{name}.cs", text);

    private Task ChangeHelperAsync() => ChangeAsync("Helper", "class Helper { int h; }");

    /// <summary>Records every source of App, each killed by the test file named after it.</summary>
    private void RecordEach() => ws.Record(ws.Killed("Foo.cs", ["FooTests"]), ws.Killed("Store.cs", ["StoreTests"]), ws.Killed("Sub/Bar.cs", ["BarTests"]));

    private async Task<IReadOnlyList<string>> LinesAsync()
    {
        var outcome = await ws.PrintAsync();
        outcome.ExitCode.Should().Be(0, outcome.Error);
        return outcome.Lines;
    }

    private async Task<IEnumerable<string>> MutatedAsync()
        => (await LinesAsync()).Where(line => line.StartsWith("**/", StringComparison.Ordinal)).Select(line => line["**/App/".Length..]);

    // What it selects

    [Fact]
    public async Task ASourceWithAMutantOnlyItsUsersKill_IsSelected_AndTheRunSaysSo()
    {
        await ChangeHelperAsync();
        ws.Record(ws.Killed("Foo.cs", ["StoreTests"], ["FooTests"]), ws.Killed("Store.cs", ["BarTests", "FooTests"]), ws.Killed("Sub/Bar.cs", ["BarTests"]));

        (await LinesAsync()).Should().Equal(
            "narrowed App.Tests.Unit/Helper.cs to the tests that use it: App.Tests.Unit/FooTests.cs",
            "App, only tests the changes reach kill a mutant of: App/Foo.cs",
            "--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task TheChangedSourcesAndTheSubjectsOfChangedTests_AreSelectedToo()
    {
        await ChangeHelperAsync();
        await ChangeAsync("StoreTests", "class StoreTests { int t; }");
        RecordEach();
        await ws.ChangeAsync("src/Other/Gadget.cs", "class Gadget { int g; }");

        (await LinesAsync()).Where(line => line.StartsWith("**/", StringComparison.Ordinal)).Should().Equal("**/App/Foo.cs", "**/App/Store.cs", "**/Other/Gadget.cs");
    }

    [Fact]
    public async Task AMutantTwoChangedSupportFilesReachTheKillersOf_IsNotMissed()
    {
        await ChangeHelperAsync();
        await ChangeAsync("Other", "class Other { int o; }");
        ws.Record(ws.Killed("Foo.cs", ["BarTests"]), ws.Killed("Store.cs", ["BarTests", "FooTests"]), ws.Killed("Sub/Bar.cs", ["StoreTests"]));

        (await LinesAsync()).Take(3).Should().Equal(
            "narrowed App.Tests.Unit/Helper.cs to the tests that use it: App.Tests.Unit/FooTests.cs",
            "narrowed App.Tests.Unit/Other.cs to the tests that use it: App.Tests.Unit/BarTests.cs",
            "App, only tests the changes reach kill a mutant of: App/Foo.cs App/Store.cs");
    }

    [Fact]
    public async Task AChangedTest_CountsWithTheTestsOfAChangedSupportFile_ButNotAlone()
    {
        await ChangeHelperAsync();
        await ChangeAsync("BarTests", "class BarTests { Other o; int t; }");
        ws.Record(ws.Killed("Foo.cs", ["BarTests"]), ws.Killed("Store.cs", ["BarTests", "FooTests"]), ws.Killed("Sub/Bar.cs", ["StoreTests"]));

        (await MutatedAsync()).Should().Equal(["Store.cs", "Sub/Bar.cs"], "Bar.cs is the changed test's subject");
    }

    [Fact]
    public async Task ChangedTestsAlone_SelectOnlyTheirSubjects()
    {
        await ChangeAsync("FooTests", "class FooTests { Helper h; int t; }");
        ws.Record(ws.Killed("Store.cs", ["FooTests"]));

        (await LinesAsync()).Should().Equal("--project", "App.csproj", "-m", "**/App/Foo.cs", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task WhenNothingDependsOnItsTestsAlone_NothingIsSelected_AndTheRunSaysSo()
    {
        await ChangeHelperAsync();
        ws.Record(ws.Killed("Foo.cs", ["StoreTests"]), ws.Killed("Store.cs", ["StoreTests"]), ws.Killed("Sub/Bar.cs"));

        (await LinesAsync()).Should().Equal(
            "narrowed App.Tests.Unit/Helper.cs to the tests that use it: App.Tests.Unit/FooTests.cs",
            "App, only tests the changes reach kill a mutant of: no file",
            "nothing to mutate under src/ since base");
    }

    [Fact]
    public async Task TheNarrowedRun_IsAScopedOne()
    {
        ws.Recorded.Environment.Remove("CI");
        await ChangeHelperAsync();
        RecordEach();

        await ws.RunAsync("--base", "base");

        var sweep = ws.Recorded.Runs[^1].Steps[1];
        sweep.Whole.Should().BeNull();
        sweep.Files.Should().Equal("src/App/Foo.cs");
    }

    [Fact]
    public async Task CisPlan_StillRunsTheProjectWhole()
    {
        await ChangeHelperAsync();
        RecordEach();

        var plan = await ws.PlanAsync();

        plan.Error.Should().Be($"{unseen}App.Tests.Unit/Helper.cs\n");
        plan.Output.Should().Contain("\"args\":[\"--project\",\"App.csproj\"]");
        (await MutatedAsync()).Should().Equal("Foo.cs");
    }

    // Which result it reads

    private FileResult Bar => ws.Killed("Sub/Bar.cs", ["BarTests"]);

    private async Task BarIsSelectedForWantOfAResultAsync()
    {
        await ChangeHelperAsync();

        var lines = await LinesAsync();

        lines.Should().HaveElementAt(1, "App, only tests the changes reach kill a mutant of: App/Foo.cs");
        lines.Should().HaveElementAt(2, "App, without a usable earlier result: App/Sub/Bar.cs");
        lines.Should().ContainInConsecutiveOrder("-m", "**/App/Foo.cs", "-m", "**/App/Sub/Bar.cs", "-m", "!**/Migrations/**");
    }

    [Fact]
    public Task ASourceNoRunMutated_IsSelected_AndNamedApart()
    {
        ws.Record(ws.Killed("Foo.cs", ["FooTests"]), ws.Killed("Store.cs", ["StoreTests"]));

        return BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public Task ASourceWhoseResultHasNoKillerSets_IsSelected_AndNamedApart()
    {
        ws.Record(ws.Killed("Foo.cs", ["FooTests"]), ws.Killed("Store.cs", ["StoreTests"]), Bar with { KillerSets = null });

        return BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public async Task ASourceChangedSinceItsResult_IsSelected_AndNamedApart()
    {
        RecordEach();
        await ws.WriteAsync("src/App/Sub/Bar.cs", "class Bar { int b; }\n");

        await BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public Task ASourceWithASurvivorNewerThanItsPass_IsSelected_AndNamedApart()
    {
        RecordEach();
        ws.Record(Bar with { Survived = 1 });

        return BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public Task ASourceAMutantOfWhichADeletedTestKilled_IsSelected_AndNamedApart()
    {
        RecordEach();
        ws.Record(ws.Killed("Sub/Bar.cs", ["BarTests"], ["GoneTests", "StoreTests"]));

        return BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public Task ASourceWithADetectedMutantThatNamesNoTest_IsSelected_AndNamedApart()
    {
        RecordEach();
        ws.Record(ws.Killed("Sub/Bar.cs", ["BarTests"], []));

        return BarIsSelectedForWantOfAResultAsync();
    }

    [Fact]
    public async Task TheNewestResultOfThePresentText_IsRead_PastANewerOneOfAnotherText()
    {
        await ChangeHelperAsync();
        ws.Record(ws.Killed("Foo.cs", ["FooTests"]));
        RecordEach();
        ws.Record(ws.Killed("Foo.cs", ["StoreTests"]));
        ws.Record(ws.Killed("Foo.cs", ["FooTests"]) with { KillerSets = new KillerSets("another", [["src/App.Tests.Unit/FooTests.cs"]]) });

        (await LinesAsync()).Should().HaveElementAt(1, "App, only tests the changes reach kill a mutant of: no file");
    }

    // When it cannot tell

    [Fact]
    public async Task WithoutAnyUsableResult_TheProjectRunsWhole_AndSaysWhy()
    {
        await ChangeHelperAsync();

        (await LinesAsync()).Should().Equal(
            $"{unseen}App.Tests.Unit/Helper.cs (no usable result of an earlier run is recorded for App)",
            "--project", "App.csproj", "-m", "!**/Migrations/**", "-m", "!**/App/Program.cs");
    }

    [Fact]
    public async Task AFileNoTestUses_RunsTheProjectWhole_BesideOneThatCouldBeNarrowed()
    {
        await ChangeHelperAsync();
        await ChangeAsync("Lonely", "class Lonely {}");
        await ChangeAsync("Alone", "class Alone {}");
        RecordEach();

        (await LinesAsync()).Should().HaveElementAt(
            0,
            $"{unseen}App.Tests.Unit/Alone.cs App.Tests.Unit/Helper.cs App.Tests.Unit/Lonely.cs (no test names App.Tests.Unit/Alone.cs; no test names App.Tests.Unit/Lonely.cs)");
    }

    [Fact]
    public async Task AFileUsedByOneThatActsUnnamed_RunsTheProjectWhole()
    {
        await ChangeHelperAsync();
        await ChangeAsync("Second", "class Second { Helper h; }");
        await TestAsync("GlobalUsings", "global using static Helper;");
        RecordEach();

        (await LinesAsync()).Should().HaveElementAt(
            0, $"{unseen}App.Tests.Unit/Helper.cs App.Tests.Unit/Second.cs (App.Tests.Unit/GlobalUsings.cs can act on tests that do not name it; no test names App.Tests.Unit/Second.cs)");
    }

    [Fact]
    public async Task AProjectRunWholeForAnotherChange_IsNotNarrowed()
    {
        await ChangeHelperAsync();
        await ws.ChangeAsync("src/App/App.props", "<Project />");
        RecordEach();

        (await LinesAsync()).Should().HaveElementAt(0, $"{unseen}App/App.props App.Tests.Unit/Helper.cs");
    }
}
