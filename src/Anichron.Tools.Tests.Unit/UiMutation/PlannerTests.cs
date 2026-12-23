using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>
/// A checkout whose UI holds src/shared/a.ts and b.ts, src/app/router.tsx and View.tsx, and a declaration file, every
/// one line long, and two test files; a baseline is measured on <c>base</c>, the merge-base with <c>base</c>, unless a
/// test says otherwise.
/// </summary>
public sealed class PlannerTests : IDisposable
{
    private readonly UiCheckout checkout = new();
    private readonly FakeRepository repository;
    private readonly FakeActions actions = new();
    private readonly FakeScripts scripts = new();
    private readonly StringWriter output = new();
    private readonly JsonObject files = [];
    private readonly Planner planner;

    public PlannerTests()
    {
        repository = new FakeRepository(checkout.Paths.Root);
        var seeder = new Seeder(repository, actions, new MeasurementSetup(repository, CancellationToken.None), checkout.Paths, CancellationToken.None);
        planner = new Planner(repository, scripts, seeder, new Measurement(repository, seeder, new MeasurementSetup(repository, CancellationToken.None), checkout.Paths, CancellationToken.None), checkout.Paths, CancellationToken.None);
        foreach (var (path, name) in new[] { ("src/shared/a.ts", "a"), ("src/shared/b.ts", "b"), ("src/app/router.tsx", "r"), ("src/app/View.tsx", "v") })
            checkout.Write(path, $"export const {name} = 1;\n");
        checkout.Write("src/shared/a.test.ts", "it('a');\nit('b');\n");
        checkout.Write("src/shared/other.test.ts", "it('c');\n");
        checkout.Write("src/shared/types.d.ts", "export {};\n");
    }

    public void Dispose()
    {
        output.Dispose();
        checkout.Dispose();
    }

    private string PlanPath => checkout.Scratch("plan.json");

    private string[] Said => output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private JsonObject Plan => JsonNode.Parse(File.ReadAllText(PlanPath))!.AsObject();

    private string Shape(params string[] keys) => new JsonObject(keys.Select(key => KeyValuePair.Create(key, Plan[key]?.DeepClone()))).ToJsonString();

    private Task PlanAsync(int? pr = null) => planner.PlanAsync("base", pr, PlanPath, output);

    /// <summary>Adds <paramref name="count"/> mutants of <paramref name="path"/> on lines <paramref name="from"/> to <paramref name="to"/>.</summary>
    /// <param name="path">The file, whose content now is the source it was measured on.</param>
    /// <param name="count">How many.</param>
    /// <param name="from">The first line.</param>
    /// <param name="to">The last line, <paramref name="from"/> when not given.</param>
    /// <param name="test">The test that killed them.</param>
    /// <param name="isStatic">Whether they are static.</param>
    /// <param name="testRuns">The test runs recorded for each, or none.</param>
    private PlannerTests Mutants(string path, int count, int from = 1, int? to = null, string test = "2", bool isStatic = false, int? testRuns = null)
    {
        var source = checkout.Read(path);
        var file = files[path] ??= new JsonObject { ["language"] = "typescript", ["source"] = source == "<missing>" ? "" : source, ["mutants"] = new JsonArray() };
        var mutants = file["mutants"]!.AsArray();
        for (var i = 0; i < count; i++)
        {
            mutants.Add(new JsonObject
            {
                ["id"] = $"{mutants.Count}",
                ["mutatorName"] = "BooleanLiteral",
                ["status"] = "Killed",
                ["static"] = isStatic,
                ["coveredBy"] = new JsonArray(test),
                ["killedBy"] = new JsonArray(test),
                ["location"] = new JsonObject
                {
                    ["start"] = new JsonObject { ["line"] = from, ["column"] = 1 },
                    ["end"] = new JsonObject { ["line"] = to ?? from, ["column"] = 2 },
                },
            });
            if (testRuns is { } runs)
                mutants[^1]!["testsCompleted"] = runs;
        }

        return this;
    }

    /// <summary>
    /// The baseline of the mutants added and the test files as they are now, measured on <paramref name="commit"/>;
    /// tests 0 and 1 start on lines 1 and 2 of a.test.ts, 2 on line 1 of other.test.ts.
    /// </summary>
    /// <param name="commit">The commit, or none.</param>
    private string Baseline(string? commit = "base")
    {
        var report = new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["files"] = files.DeepClone(),
            ["testFiles"] = new JsonObject
            {
                ["src/shared/a.test.ts"] = TestFile("src/shared/a.test.ts", ("0", 1), ("1", 2)),
                ["src/shared/other.test.ts"] = TestFile("src/shared/other.test.ts", ("2", 1)),
            },
        }.ToJsonString();
        checkout.Baseline(report, commit);
        return report;
    }

    private JsonObject TestFile(string path, params (string Id, int Line)[] tests) => new()
    {
        ["source"] = checkout.Read(path),
        ["tests"] = new JsonArray([.. tests.Select(test => new JsonObject { ["id"] = test.Id, ["name"] = "t", ["location"] = new JsonObject { ["start"] = new JsonObject { ["line"] = test.Line, ["column"] = 1 } } })]),
    };

    /// <summary>Changes <paramref name="path"/> since the baseline's source, on the lines its diff's hunk names.</summary>
    /// <param name="path">The file.</param>
    /// <param name="hunk">git's hunk header.</param>
    private void Change(string path, string hunk = "@@ -1 +1 @@")
    {
        checkout.Write(path, "export const changed = 2;\n");
        repository.ChangedInUi("base", path);
        repository.Diffs[Path.Combine(checkout.Paths.Ui, path)] = $"diff --git a/x b/y\n--- a/x\n+++ b/y\n{hunk}\n-old\n+new\n";
    }

    [Fact]
    public async Task NoUiChange_PlansNoShard()
    {
        repository.Changed["base"] = ["README.md"];

        await PlanAsync();

        Said.Should().Equal("nothing changed under src/Anichron.UI since base; nothing to mutate");
        Shape("shards", "split", "estimate").Should().Be(/*lang=json,strict*/ """{"shards":[],"split":[],"estimate":null}""");
        Plan["mutate"]!.ToJsonString().Should().Be("""["src/**/*.ts","src/app/router.tsx","!src/**/*.test.ts","!src/**/*.d.ts","!src/i18n/locales/**"]""");
        Plan.ContainsKey("full").Should().BeFalse();
    }

    [Fact]
    public async Task UnderTheSplitBar_PlansOneShardAndRunsNothing()
    {
        Mutants("src/shared/a.ts", 150).Mutants("src/shared/b.ts", 40).Baseline();
        Change("src/shared/a.ts");

        await PlanAsync();

        Shape("shards", "split", "estimate").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"split":[],"estimate":{"total":150,"shards":[150]}}""");
        Plan["mutate"]!.AsArray().Count.Should().Be(5);
        Said.Should().Equal("planned 1 shard: 150 estimated re-tests");
    }

    [Fact]
    public async Task OverTheCap_SplitsWholeFilesLargestFirstOntoTheLightestShardWithRoom()
    {
        Mutants("src/shared/a.ts", 600).Mutants("src/shared/b.ts", 500).Mutants("src/app/router.tsx", 400).Baseline();
        Change("src/shared/a.ts");
        Change("src/shared/b.ts");
        Change("src/app/router.tsx");

        await PlanAsync();

        Shape("shards", "split", "estimate").Should().Be(
            /*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2}],"split":[["src/app/router.tsx","src/shared/b.ts"]],"estimate":{"total":1500,"shards":[600,900]}}""");
        Said.Should().Equal("planned 2 shards: 1500 estimated re-tests; shard 2 takes src/app/router.tsx src/shared/b.ts");
    }

    [Fact]
    public async Task ARunOfManyMutants_TakesAShardPerThousand()
    {
        Mutants("src/shared/a.ts", 900).Mutants("src/shared/b.ts", 800).Mutants("src/app/router.tsx", 500).Baseline();
        Change("src/shared/a.ts");
        Change("src/shared/b.ts");
        Change("src/app/router.tsx");

        await PlanAsync();

        Shape("shards", "split", "estimate").Should().Be(
            /*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2},{"shard":3}],"split":[["src/shared/b.ts"],["src/app/router.tsx"]],"estimate":{"total":2200,"shards":[900,800,500]}}""");
        Said.Should().Equal("planned 3 shards: 2200 estimated re-tests; shard 2 takes src/shared/b.ts; shard 3 takes src/app/router.tsx");
    }

    [Fact]
    public async Task TheShards_BalanceTheTestRunsTheBaselineRecorded()
    {
        Mutants("src/shared/a.ts", 500, testRuns: 1).Mutants("src/shared/b.ts", 400, testRuns: 100).Mutants("src/app/router.tsx", 300).Baseline();
        Change("src/shared/a.ts");
        Change("src/shared/b.ts");
        Change("src/app/router.tsx");

        await PlanAsync();

        Shape("split", "estimate").Should().Be(
            /*lang=json,strict*/ """{"split":[["src/app/router.tsx","src/shared/a.ts"]],"estimate":{"total":1200,"shards":[400,800]}}""");
    }

    [Fact]
    public async Task EveryMutantRun_AlsoWeighsAFixedCost()
    {
        Mutants("src/shared/a.ts", 100, testRuns: 10).Mutants("src/shared/b.ts", 900, testRuns: 1).Mutants("src/app/router.tsx", 200, testRuns: 4).Baseline();
        Change("src/shared/a.ts");
        Change("src/shared/b.ts");
        Change("src/app/router.tsx");

        await PlanAsync();

        Shape("split", "estimate").Should().Be(
            /*lang=json,strict*/ """{"split":[["src/app/router.tsx","src/shared/a.ts"]],"estimate":{"total":1200,"shards":[900,300]}}""");
    }

    [Fact]
    public async Task AChangedTest_ReTestsTheMutantsItKilled()
    {
        checkout.Write("src/shared/c.ts", "export const c = 1;\n");
        Mutants("src/shared/a.ts", 700, test: "0").Mutants("src/shared/b.ts", 600, test: "1")
            .Mutants("src/shared/c.ts", 20).Mutants("src/app/router.tsx", 5, isStatic: true).Baseline();
        Change("src/shared/a.test.ts", "@@ -2 +2 @@");

        await PlanAsync();

        Shape("split", "estimate").Should().Be(/*lang=json,strict*/ """{"split":[["src/shared/b.ts"]],"estimate":{"total":1300,"shards":[700,600]}}""");
    }

    [Fact]
    public async Task AChangedTest_LeavesTheOtherTestsOfItsFileUnchanged()
    {
        Mutants("src/shared/a.ts", 130, test: "0").Mutants("src/shared/b.ts", 90, test: "1").Baseline();
        Change("src/shared/a.test.ts", "@@ -3,0 +4 @@");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":90,"shards":[90]}}""");
    }

    [Fact]
    public async Task AGoneTestFile_ReTestsWhatItsTestsKilled()
    {
        Mutants("src/shared/a.ts", 130, test: "0").Mutants("src/shared/b.ts", 9).Baseline();
        File.Delete(Path.Combine(checkout.Paths.Ui, "src/shared/other.test.ts"));
        Change("src/app/View.tsx");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":9,"shards":[9]}}""");
    }

    [Fact]
    public async Task ATestFileMeasuredWithoutItsSource_ChangesNoTest()
    {
        Mutants("src/shared/a.ts", 130, test: "0").Baseline();
        var report = JsonNode.Parse(checkout.Read("reports/stryker-incremental.json"))!;
        report["testFiles"]!["src/shared/a.test.ts"]!.AsObject().Remove("source");
        checkout.Baseline(report.ToJsonString(), "base");
        Change("src/shared/a.test.ts");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":0,"shards":[0]}}""");
    }

    [Fact]
    public async Task ABaselineWithoutTestFiles_ReTestsEveryKilledMutant()
    {
        Mutants("src/shared/a.ts", 7).Baseline();
        var report = JsonNode.Parse(checkout.Read("reports/stryker-incremental.json"))!.AsObject();
        report.Remove("testFiles");
        checkout.Baseline(report.ToJsonString(), "base");
        Change("src/app/View.tsx");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":7,"shards":[7]}}""");
    }

    [Fact]
    public async Task ATestFileChangedSinceTheRefButNotSinceItsSource_ChangesNoTest()
    {
        Mutants("src/shared/a.ts", 10, test: "0").Baseline();
        repository.ChangedInUi("base", "src/shared/a.test.ts");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":0,"shards":[0]}}""");
    }

    [Fact]
    public async Task AFileTheScopeLeftOrThatIsGone_IsNeverSplitOff()
    {
        checkout.Write("src/shared/c.ts", "export const c = 1;\n");
        Mutants("src/shared/a.ts", 600).Mutants("src/shared/b.ts", 5000).Mutants("src/shared/c.ts", 500).Mutants("src/shared/d.ts", 4000).Baseline();
        scripts.OutOfScope.Add("src/shared/b.ts");
        Change("src/shared/a.ts");
        Change("src/shared/b.ts");
        Change("src/shared/c.ts");

        await PlanAsync();

        Shape("split", "estimate").Should().Be(/*lang=json,strict*/ """{"split":[["src/shared/c.ts"]],"estimate":{"total":1100,"shards":[600,500]}}""");
        scripts.ScopeChecks.Should().ContainSingle().Which.Should().Equal("src/shared/a.ts", "src/shared/b.ts", "src/shared/c.ts");
    }

    [Fact]
    public async Task OnlyFilesOutOfScopeChanged_PlansOneShardOfNothing()
    {
        Mutants("src/shared/a.ts", 300).Baseline();
        scripts.OutOfScope.Add("src/shared/a.ts");
        Change("src/app/View.tsx");

        await PlanAsync();

        Shape("shards", "split", "estimate").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"split":[],"estimate":{"total":0,"shards":[0]}}""");
    }

    [Fact]
    public async Task AScopeCheckThatCannotRun_FailsThePlan()
    {
        Mutants("src/shared/a.ts", 300).Baseline();
        Change("src/shared/a.ts");
        scripts.ScopeFails = true;

        await FluentActions.Awaiting(() => PlanAsync()).Should().ThrowAsync<ToolStopException>();
    }

    private IReadOnlyList<string> Hinted
        => [.. JsonNode.Parse(checkout.Hints)!.AsArray().Select(hint => $"{hint!["file"]}:{hint["start"]!["line"]} {hint["killer"]}")];

    [Fact]
    public async Task AnIncrementalPlan_HandsTheShardsTheSeedsKillers()
    {
        Mutants("src/shared/a.ts", 1, from: 3, test: "1").Mutants("src/shared/b.ts", 1, from: 5).Baseline();
        Change("src/shared/a.ts");

        await PlanAsync(7);

        Hinted.Should().Equal("src/shared/a.ts:2 src/shared/a.test.ts#t", "src/shared/b.ts:4 src/shared/other.test.ts#t");
    }

    [Fact]
    public async Task APlanWithNoBaseline_HandsTheShardsNoHints()
    {
        checkout.Write("reports/hints.json", "[]");
        Change("src/shared/a.ts");

        await PlanAsync(7);

        checkout.Hints.Should().Be("<missing>");
    }

    [Fact]
    public async Task AFullPlan_HandsTheShardsTheKillersOfTheBaselineItDrops()
    {
        repository.Commit("seeded");
        var report = Mutants("src/shared/a.ts", 1, from: 3).Baseline(commit: null);
        File.Delete(checkout.Reports.Report);
        actions.Master("seeded", report);

        await PlanAsync(0);

        checkout.Reports.Exists.Should().BeFalse();
        Hinted.Should().Equal("src/shared/a.ts:2 src/shared/other.test.ts#t");
    }

    private bool IsPacked(string file)
        => File.ReadAllText(checkout.Scratch(file)) == File.ReadAllText(Path.Combine(checkout.Paths.Root, file));

    private string[] Carried => [.. Plan["carries"]!.AsArray().Select(file => file!.GetValue<string>())];

    [Fact]
    public async Task AnIncrementalPlan_CarriesTheHintsAndTheSeedBesideIt()
    {
        Mutants("src/shared/a.ts", 1).Baseline();
        Change("src/shared/a.ts");

        await PlanAsync(7);

        Carried.Should().Equal(
            "src/Anichron.UI/reports/hints.json",
            "src/Anichron.UI/reports/stryker-incremental.json",
            "src/Anichron.UI/reports/stryker-incremental.commit");
        Carried.Should().OnlyContain(file => IsPacked(file));
    }

    [Fact]
    public async Task HintsTheConfigNamesElsewhere_AreCarriedFromThere()
    {
        var config = JsonNode.Parse(checkout.Read("stryker.config.json"))!;
        config["killerFirst"]!["hints"] = "reports/moved/killers.json";
        checkout.Write("stryker.config.json", config.ToJsonString());
        Directory.CreateDirectory(Path.Combine(checkout.Paths.Reports, "moved"));
        Mutants("src/shared/a.ts", 1).Baseline();
        Change("src/shared/a.ts");

        await PlanAsync(7);

        Carried.Should().Contain("src/Anichron.UI/reports/moved/killers.json").And.NotContain("src/Anichron.UI/reports/hints.json");
    }

    [Fact]
    public async Task APlanWithNoBaseline_CarriesNothing()
    {
        Change("src/shared/a.ts");

        await PlanAsync(7);

        Carried.Should().BeEmpty();
    }

    [Fact]
    public async Task AFullPlan_CarriesTheHintsButNoSeed()
    {
        repository.Commit("seeded");
        var report = Mutants("src/shared/a.ts", 1, from: 3).Baseline(commit: null);
        File.Delete(checkout.Reports.Report);
        actions.Master("seeded", report);

        await PlanAsync(0);

        Carried.Should().Equal("src/Anichron.UI/reports/hints.json");
    }

    [Fact]
    public async Task APlanOfNoChange_CarriesNothing()
    {
        repository.Changed["base"] = ["README.md"];

        await PlanAsync();

        Carried.Should().BeEmpty();
    }

    [Fact]
    public async Task AFullPlanWithNoBaseline_HandsTheShardsNoHints()
    {
        checkout.Write("reports/hints.json", "[]");

        await PlanAsync(0);

        checkout.Hints.Should().Be("<missing>");
    }

    [Fact]
    public async Task NoBaseline_PlansOneShardOfEveryMutant()
    {
        Change("src/shared/a.ts");

        await PlanAsync(7);

        Shape("shards", "split", "estimate").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"split":[],"estimate":null}""");
        Said.Should().Equal("no incremental baseline from master; every mutant runs", "planned 1 shard: every mutant, estimated re-tests");
    }

    [Fact]
    public async Task NoBaseline_SplitsTheFilesInScopeByTheirLines()
    {
        checkout.Write("src/shared/a.ts", string.Concat(Enumerable.Repeat("a;\n", 900)));
        checkout.Write("src/shared/b.ts", string.Concat(Enumerable.Repeat("b;\n", 500)));
        repository.Tracked.AddRange(["src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/b.ts"]);
        Change("src/shared/b.ts");
        checkout.Write("src/shared/b.ts", string.Concat(Enumerable.Repeat("b;\n", 500)));

        await PlanAsync(7);

        Shape("shards", "split", "estimate").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2}],"split":[["src/shared/b.ts"]],"estimate":null}""");
        Plan.ContainsKey("full").Should().BeFalse();
        Said.Should().Equal(
            "no incremental baseline from master; every mutant runs",
            "planned 2 shards: every mutant, estimated re-tests; shard 2 takes src/shared/b.ts");
    }

    [Fact]
    public async Task APullRequestsSeedOnAnUnknownCommit_IsLeftForTheShards()
    {
        var report = Mutants("src/shared/a.ts", 300).Mutants("src/shared/b.ts", 100).Baseline(commit: null);
        File.Delete(checkout.Reports.Report);
        actions.PullRequestRun(7, 500, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, report, "elsewhere", "fingerprint-head");
        Change("src/shared/b.ts");

        await PlanAsync(7);

        Said[0].Should().Be("seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks");
        checkout.Read("reports/stryker-incremental.json").Should().Be(report);
        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":100,"shards":[100]}}""");
    }

    [Fact]
    public async Task ASetupChangedSinceTheSeed_IsNoted()
    {
        Mutants("src/shared/a.ts", 3).Baseline();
        Change("src/shared/a.ts");
        repository.ChangedInUi("base", "stryker/static-leaks.ts");

        await PlanAsync();

        Said[0].Should().StartWith("the measurement setup changed since the baseline's commit: stryker/static-leaks.ts");
    }

    [Theory]
    [InlineData("@@ -4 +4 @@", 23)]
    [InlineData("@@ -5,0 +6 @@", 0)]
    [InlineData("@@ -2,0 +3 @@", 3)]
    [InlineData("@@ -3 +2,0 @@", 23)]
    public async Task AChangedLine_ReTestsOnlyTheMutantsOnIt(string hunk, int estimate)
    {
        Mutants("src/shared/a.ts", 10, from: 2, test: "0").Mutants("src/shared/a.ts", 20, from: 4).Mutants("src/shared/a.ts", 3, from: 1, to: 5).Baseline();
        Change("src/shared/a.ts", hunk);

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(estimate);
    }

    [Fact]
    public async Task AChangedFileAndAChangedTest_AddUp()
    {
        Mutants("src/shared/a.ts", 10, from: 2, test: "0").Mutants("src/shared/a.ts", 20, from: 4).Mutants("src/shared/a.ts", 3, from: 1, to: 5).Baseline();
        Change("src/shared/a.ts", "@@ -4 +4 @@");
        Change("src/shared/a.test.ts");

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(33);
    }

    [Fact]
    public async Task AFileMeasuredWithoutItsSource_ReTestsEveryMutant()
    {
        Mutants("src/shared/a.ts", 10, from: 2).Mutants("src/shared/a.ts", 20, from: 4).Mutants("src/shared/a.ts", 3, from: 1, to: 5);
        files["src/shared/a.ts"]!.AsObject().Remove("source");
        Baseline();
        Change("src/shared/b.ts");

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(33);
    }

    [Fact]
    public async Task AFileMeasuredWithANonTextSource_ReTestsEveryMutant()
    {
        Mutants("src/shared/a.ts", 4);
        files["src/shared/a.ts"]!["source"] = 7;
        Baseline();
        Change("src/shared/b.ts");

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(4);
    }

    [Fact]
    public async Task AFileUnchangedSinceTheRefButNotSinceItsSource_ReTestsItsChangedLines()
    {
        Mutants("src/shared/a.ts", 10, from: 2).Mutants("src/shared/a.ts", 20, from: 4).Mutants("src/shared/a.ts", 3, from: 1, to: 5);
        files["src/shared/a.ts"]!["source"] = "measured elsewhere\n";
        Baseline();
        repository.Diffs[Path.Combine(checkout.Paths.Ui, "src/shared/a.ts")] = "@@ -4 +4 @@\n";
        Change("src/shared/b.ts");

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(23);
    }

    [Fact]
    public async Task AFileTheSameAsItsSource_ReTestsNothingOnLines()
    {
        Mutants("src/shared/a.ts", 5).Baseline();
        Change("src/shared/b.ts");

        await PlanAsync();

        Plan["estimate"]!["total"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task AFullPlan_SplitsEveryMutantOfMastersBaselineUnderAnySetupAndHandsTheShardsNoSeed()
    {
        repository.Commit("seeded");
        var report = Mutants("src/shared/a.ts", 600).Mutants("src/shared/b.ts", 500).Mutants("src/app/router.tsx", 400).Baseline(commit: null);
        File.Delete(checkout.Reports.Report);
        actions.Master("seeded", report);

        await PlanAsync(0);

        Shape("shards", "split", "estimate", "full").Should().Be(
            /*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2}],"split":[["src/app/router.tsx","src/shared/b.ts"]],"estimate":{"total":1500,"shards":[600,900]},"full":true}""");
        Directory.EnumerateFiles(checkout.Paths.Reports, $"{BaselineFiles.Name}.*").Should().BeEmpty();
        Said.Should().Equal("planned 2 shards of a full run: 1500 re-tests; shard 2 takes src/app/router.tsx src/shared/b.ts");
        repository.Calls.Should().BeEmpty("a full plan compares nothing");
    }

    [Fact]
    public async Task AFileTheBaselineLacks_IsEstimatedByItsLinesAtTheBaselinesRate()
    {
        Mutants("src/shared/a.ts", 4).Baseline();
        checkout.Write("src/shared/c.ts", "one\ntwo\nthree\n");
        repository.Tracked.AddRange(["src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/c.ts", "src/Anichron.UI/src/shared/a.test.ts"]);
        Change("src/app/View.tsx");

        await PlanAsync();

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":12,"shards":[12]}}""");
        scripts.ScopeChecks.Should().ContainSingle().Which.Should().Equal("src/shared/a.test.ts", "src/shared/a.ts", "src/shared/c.ts");
    }

    [Fact]
    public async Task AFullPlan_EstimatesAFileTheBaselineLacksToo()
    {
        Mutants("src/shared/a.ts", 4).Baseline(commit: "unknown");
        checkout.Write("src/shared/c.ts", "one\ntwo\nthree\n");
        repository.Tracked.Add("src/Anichron.UI/src/shared/c.ts");

        await PlanAsync(0);

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":16,"shards":[16]}}""");
    }

    [Fact]
    public async Task AFullPlanWithALocalBaseline_UsesItAndDropsIt()
    {
        Mutants("src/shared/a.ts", 20).Baseline(commit: "unknown");

        await PlanAsync(0);

        Shape("estimate").Should().Be(/*lang=json,strict*/ """{"estimate":{"total":20,"shards":[20]}}""");
        actions.Downloads.Should().BeEmpty();
        Directory.EnumerateFiles(checkout.Paths.Reports, $"{BaselineFiles.Name}.*").Should().BeEmpty();
    }

    [Fact]
    public async Task AFullPlanWithoutABaseline_SplitsTheFilesInScopeByTheirLines()
    {
        checkout.Write("src/shared/a.ts", string.Concat(Enumerable.Range(1, 600).Select(n => $"export const a{n} = 1;\n")));
        checkout.Write("src/shared/b.ts", string.Concat(Enumerable.Range(1, 500).Select(n => $"export const b{n} = 1;\n")));
        checkout.Write("src/app/router.tsx", string.Concat(Enumerable.Range(1, 400).Select(n => $"export const r{n} = 1;\n")));
        checkout.Write("src/app/View.tsx", string.Concat(Enumerable.Range(1, 500).Select(n => $"export const v{n} = 1;\n")));
        checkout.Write("src/shared/empty.ts", "");
        repository.Tracked.AddRange(["src/Anichron.UI/src/app/View.tsx", "src/Anichron.UI/src/app/router.tsx", "src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/b.ts", "src/Anichron.UI/src/shared/empty.ts"]);

        await PlanAsync(0);

        Shape("shards", "split", "estimate", "full").Should().Be(
            /*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2}],"split":[["src/app/router.tsx","src/shared/b.ts"]],"estimate":null,"full":true}""");
        Said.Should().Equal("planned 2 shards of a full run: unestimated, re-tests; shard 2 takes src/app/router.tsx src/shared/b.ts");
    }

    [Fact]
    public async Task AFullPlanWithoutABaseline_UpToTheCapOfLines_IsOneShard()
    {
        checkout.Write("src/shared/a.ts", string.Concat(Enumerable.Range(1, 999).Select(n => $"export const a{n} = 1;\n")));
        repository.Tracked.AddRange(["src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/b.ts"]);

        await PlanAsync(0);

        Shape("shards", "split", "full").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"split":[],"full":true}""");
    }

    [Fact]
    public async Task AFullPlanWithoutABaseline_WeighsAFileByItsLinesNotItsLength()
    {
        checkout.Write("src/shared/a.ts", string.Concat(Enumerable.Repeat("a;\n", 1000)));
        checkout.Write("src/shared/b.ts", $"export const aLongerLine = '{new string('x', 5000)}';\n");
        repository.Tracked.AddRange(["src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/b.ts"]);

        await PlanAsync(0);

        Shape("split").Should().Be(/*lang=json,strict*/ """{"split":[["src/shared/b.ts"]]}""");
    }

    [Fact]
    public async Task AFullPlanWithoutABaseline_NeverSplitsOffAnEmptyFile()
    {
        checkout.Write("src/shared/a.ts", string.Concat(Enumerable.Repeat("a;\n", 900)));
        checkout.Write("src/shared/b.ts", string.Concat(Enumerable.Repeat("b;\n", 500)));
        checkout.Write("src/shared/empty.ts", "");
        repository.Tracked.AddRange(["src/Anichron.UI/src/shared/a.ts", "src/Anichron.UI/src/shared/b.ts", "src/Anichron.UI/src/shared/empty.ts"]);

        await PlanAsync(0);

        Shape("shards", "split").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1},{"shard":2}],"split":[["src/shared/b.ts"]]}""");
    }

    [Fact]
    public async Task AFullPlanWithoutABaselineOrAFileInScope_PlansOneShard()
    {
        repository.Tracked.AddRange(["src/Anichron.UI/src/app/View.tsx", "src/Anichron.UI/src/shared/a.test.ts"]);

        await PlanAsync(0);

        Shape("shards", "split", "estimate", "full").Should().Be(/*lang=json,strict*/ """{"shards":[{"shard":1}],"split":[],"estimate":null,"full":true}""");
    }
}
