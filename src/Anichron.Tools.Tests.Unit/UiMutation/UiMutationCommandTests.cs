using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Tests.Unit.Stryker;
using Anichron.Tools.Tests.Unit.Stryker.Runs;
using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class UiMutationCommandTests : IAsyncDisposable
{
    private readonly UiCheckout checkout = new();
    private readonly FakeRepository repository;
    private readonly FakeActions actions = new();
    private readonly FakeScripts scripts = new();
    private readonly StringWriter output = new();
    private readonly ExpectedTurns expecting = new();
    private readonly StringWriter log = new();
    private readonly RecordedCheckout recorded;

    public UiMutationCommandTests()
    {
        recorded = new RecordedCheckout(checkout.Paths.Root);
        recorded.Environment["CI"] = "true";
        repository = new FakeRepository(checkout.Paths.Root);
        checkout.Write("src/shared/a.ts", "export const a = 1;\n");
        checkout.Write("src/shared/b.ts", "export const b = 1;\n");
    }

    public async ValueTask DisposeAsync()
    {
        await output.DisposeAsync();
        await log.DisposeAsync();
        await recorded.DisposeAsync();
        checkout.Dispose();
    }

    private string Output => output.ToString().ReplaceLineEndings("\n");

    private string Log => log.ToString().ReplaceLineEndings("\n");

    private DateTime BaselineTime => File.GetLastWriteTimeUtc(checkout.Reports.Report);

    private IReadOnlyList<string> Ran => scripts.Runs.Should().ContainSingle().Subject;

    private Task<int> RunAsync(params string[] arguments) => RunAsync(CancellationToken.None, arguments);

    private Task<int> RunAsync(CancellationToken ct, params string[] arguments)
        => Dispatched.RunAsync(
            "ui-mutation",
            token => UiMutationCommand.RunAsync(
                arguments, new UiMutationSeams(repository, actions, scripts, recorded.Recorder(MutationRun.Ui), expecting.RunAsync), output, log, token),
            log,
            ct);

    /// <summary>A local baseline measured on <c>base</c>, and a changed UI file since.</summary>
    private void ChangedSinceALocalBaseline()
    {
        checkout.Baseline(/*lang=json,strict*/ "{\"from\":\"local\"}", commit: "base");
        repository.ChangedInUi("base", "src/shared/a.ts");
    }

    private string WritePlan(int shards, bool full = false, params string[] split)
    {
        var path = checkout.Scratch("plan.json");
        new PlanFile(shards, UiCheckout.Mutate, shards > 1 ? [split] : [], full).Write(path, null);
        return path;
    }

    private void Wrote(string report = /*lang=json,strict*/ "{\"files\":{}}") => checkout.Write("reports/stryker-incremental.json", report);

    private JsonNode? Written => JsonNode.Parse(checkout.Read("reports/stryker-incremental.json"));

    /// <summary>Each StrykerJS pass writes its report, or none when <c>null</c>, and exits with its status.</summary>
    /// <param name="passes">Each pass's report and status, in order.</param>
    private void Passes(params (JsonObject? Report, int Status)[] passes)
        => scripts.Measures = () =>
        {
            var (report, status) = passes[scripts.Runs.Count - 1];
            if (report is not null)
                Wrote(report.ToJsonString());
            scripts.Status = status;
        };

    private static (string File, JsonObject Mutant) WallClock(string file, int line) => UiReports.Mutant(file, "Timeout", line);

    [Theory]
    [InlineData]
    [InlineData("land")]
    [InlineData("setup", "now")]
    [InlineData("shard", "1")]
    [InlineData("merge", "plan", "shards")]
    [InlineData("gate")]
    [InlineData("red")]
    [InlineData("changed-ran", "0")]
    [InlineData("shard-ran", "0")]
    public async Task AnUnknownCommandOrArguments_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        Log.Should().StartWith("ui-mutation: usage: ui-mutation ");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Artifacts_NamesEveryArtifactByTreeAndPullRequest()
    {
        (await RunAsync("artifacts", "--pr", "42")).Should().Be(0);

        Output.Should().Be("incremental=ui-mutation-incremental\nred=ui-mutation-red\npr=ui-mutation-pr-tree\nplan=ui-mutation-plan\nshard=ui-mutation-shard-\nrun=ui-mutation-run-42\n");
    }

    [Theory]
    [InlineData]
    [InlineData("--pr", "0")]
    public async Task ArtifactsOfNoPullRequestOrAFullSweep_NameNoRun(params string[] arguments)
    {
        (await RunAsync(["artifacts", .. arguments])).Should().Be(0);

        Output.Should().Contain("pr=ui-mutation-pr-tree").And.NotContain("run=");
    }

    [Theory]
    [InlineData("--all")]
    [InlineData("--base")]
    [InlineData("--print")]
    [InlineData("plan.json")]
    public async Task Artifacts_TakeOnlyAPullRequest(string argument)
    {
        (await RunAsync("artifacts", argument)).Should().Be(2);

        Log.Should().Be($"ui-mutation: unknown argument: {argument}\n");
    }

    [Fact]
    public async Task Setup_PrintsTheMeasurementSetup()
    {
        (await RunAsync("setup")).Should().Be(0);

        Output.Should().Be(
            "src/Anichron.UI/stryker.config.json\nsrc/Anichron.UI/vite.config.ts\nsrc/Anichron.UI/patches\nsrc/Anichron.UI/stryker\n"
            + "src/Anichron.UI/pnpm-lock.yaml: @stryker-mutator/* @testing-library/* @vitejs/plugin-react axe-core babel-plugin-react-compiler jsdom msw vite vitest vitest-axe\n");
    }

    [Fact]
    public async Task Fingerprint_PrintsHeadsSetupFingerprint()
    {
        repository.Fingerprints["head"] = "5eab66fb";

        (await RunAsync("fingerprint")).Should().Be(0);

        Output.Should().Be("5eab66fb\n");
    }

    [Theory]
    [InlineData("--pr", "seven", "--pr takes a number: seven")]
    [InlineData("--pr", "-1", "--pr takes a number: -1")]
    [InlineData("--pr", null, "--pr needs a number")]
    [InlineData("--base", null, "--base needs a ref")]
    [InlineData("--now", null, "unknown argument: --now")]
    [InlineData("later", null, "unknown argument: later")]
    public async Task ABadOption_IsAUsageError(string option, string? value, string message)
    {
        (await RunAsync(value is null ? ["changed", option] : ["changed", option, value])).Should().Be(2);

        Log.Should().Be($"ui-mutation: {message}\n");
    }

    [Fact]
    public async Task AChangeOutsideTheUi_MutatesNothing()
    {
        repository.Changed["base"] = ["README.md"];

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Log.Should().Be("nothing changed under src/Anichron.UI since base; nothing to mutate\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangedLogic_RunsIncrementallyFromTheKeptBaseline()
    {
        ChangedSinceALocalBaseline();

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Ran.Should().BeEmpty();
        Output.Should().BeEmpty();
        Log.Should().BeEmpty();
        BaselineTime.Should().Be(DateTime.UnixEpoch);
    }

    [Fact]
    public async Task AKeptBaseline_DropsItsErroredMutants_SoTheRunReTestsThem()
    {
        checkout.Baseline(
            UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "RuntimeError", 3), UiReports.Mutant("src/a.ts", "Survived", 4)).ToJsonString(),
            commit: "base");
        repository.ChangedInUi("base", "src/shared/a.ts");

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        var statuses = Tools.Stryker.StrykerReport.Read(checkout.Reports.Report).Statuses;
        statuses.Should().Equal(new Dictionary<string, string> { ["src/a.ts#4"] = "Survived" });
    }

    [Fact]
    public async Task TheDefaultBase_IsOriginMaster()
    {
        repository.MergeBases["origin/master"] = "base";
        ChangedSinceALocalBaseline();

        (await RunAsync("changed")).Should().Be(0);

        Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task AnUnknownBase_ExitsTwo()
    {
        (await RunAsync("changed", "--base", "missing", "--print")).Should().Be(2);

        Log.Should().Be("ui-mutation: cannot find a merge-base with 'missing'; fetch it or pass --base <ref>\n");
    }

    [Fact]
    public async Task ASetupChangedSinceTheBaseline_RunsIncrementallyAndNamesIt()
    {
        ChangedSinceALocalBaseline();
        repository.ChangedInUi("base", "patches/a.patch", "stryker.config.json");

        (await RunAsync("changed", "--base", "base", "--print")).Should().Be(0);

        Log.Should().Be("the measurement setup changed since the baseline's commit: patches/a.patch stryker.config.json; incremental here, the master push re-measures every mutant\n");
    }

    [Fact]
    public async Task TheDriftIsTheBaselinesCommitsNotTheMergeBases()
    {
        repository.Commit("seed").ChangedInUi("seed", "patches/a.patch", "vite.config.ts", "src/shared/a.ts");
        repository.ChangedInUi("base", "src/shared/a.ts");
        checkout.Baseline("{}", commit: "seed");

        (await RunAsync("changed", "--base", "base", "--print")).Should().Be(0);

        Log.Should().Be("the measurement setup changed since the baseline's commit: patches/a.patch vite.config.ts; incremental here, the master push re-measures every mutant\n");
    }

    [Theory]
    [InlineData("src/app/View.tsx")]
    [InlineData("src/shared/a.test.ts")]
    public async Task AChangedViewOrDeletedTest_StillRuns(string path)
    {
        checkout.Baseline("{}", commit: "base");
        repository.ChangedInUi("base", path);

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task Print_SaysTheArgumentsAndRunsNothing()
    {
        ChangedSinceALocalBaseline();

        (await RunAsync("changed", "--base", "base", "--print")).Should().Be(0);

        Output.Should().BeEmpty();
        Log.Should().BeEmpty();
        scripts.Runs.Should().BeEmpty();
        BaselineTime.Should().NotBe(DateTime.UnixEpoch);
    }

    [Fact]
    public async Task All_RunsEveryMutantWithNoChanges()
    {
        scripts.Logs = "Found 10 mutants\n";

        (await RunAsync("changed", "--all")).Should().Be(0);

        Ran.Should().Equal("--force");
        Output.Should().Be(scripts.Logs);
        repository.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task AllWithPrint_PrintsForceAlone()
    {
        (await RunAsync("changed", "--all", "--print")).Should().Be(0);

        Output.Should().Be("--force\n");
        Log.Should().BeEmpty();
        scripts.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task NoArtifact_RunsEveryMutant()
    {
        repository.ChangedInUi("base", "src/shared/a.ts");

        (await RunAsync("changed", "--base", "base", "--pr", "7")).Should().Be(0);

        Log.Should().Be("no incremental baseline from master; every mutant runs\n");
        Ran.Should().BeEmpty();
    }

    [Fact]
    public async Task ARunThatWroteTheBaseline_RecordsHeadAndItsSetup()
    {
        ChangedSinceALocalBaseline();
        scripts.Measures = () => Wrote();

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        checkout.Reports.Commit.Should().Be("head");
        checkout.Reports.Setup.Should().Be("fingerprint-head");
    }

    [Fact]
    public async Task ARunOfEveryMutant_RecordsHeadThoughTheSeedDrifted()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");
        scripts.Measures = () => Wrote();

        await RunAsync("changed", "--all");

        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task ARunFromADriftedSeed_RecordsTheSeeds()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts", "src/shared/a.ts");
        repository.MergeBases["seed"] = "seed";
        checkout.Baseline("{}", commit: "seed");
        scripts.Measures = () => Wrote();

        (await RunAsync("changed", "--base", "seed")).Should().Be(0);

        checkout.Reports.Commit.Should().Be("seed");
        checkout.Reports.Setup.Should().Be("fingerprint-seed");
    }

    [Fact]
    public async Task ARunThatWroteNoBaseline_KeepsTheBaselinesCommitAndItsStatus()
    {
        ChangedSinceALocalBaseline();
        scripts.Status = 1;

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        checkout.Reports.Commit.Should().Be("base");
        checkout.Reports.Exists.Should().BeTrue();
    }

    [Fact]
    public async Task APullRequestRunThatWroteNoBaseline_LeavesNoFileToUpload()
    {
        ChangedSinceALocalBaseline();
        checkout.Write("reports/stryker-incremental.setup", "setup\n");
        scripts.Status = 1;

        (await RunAsync("changed", "--base", "base", "--pr", "7")).Should().Be(1);

        Directory.EnumerateFiles(checkout.Paths.Reports, $"{BaselineFiles.Name}.*").Should().BeEmpty();
    }

    [Fact]
    public async Task APullRequestRunThatFailedButWroteTheBaseline_LeavesItsFile()
    {
        ChangedSinceALocalBaseline();
        scripts.Measures = () => Wrote();
        scripts.Status = 2;

        (await RunAsync("changed", "--base", "base", "--pr", "7")).Should().Be(2);

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"files\":{}}");
    }

    [Fact]
    public async Task ARunWithNoBaselineBefore_WritesOneAndRecordsHead()
    {
        repository.ChangedInUi("base", "src/shared/a.ts");
        scripts.Measures = () => Wrote();

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task ASignal_StopsTheRunAtItsNextGitCall_AndRecordsNothing()
    {
        ChangedSinceALocalBaseline();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        (await RunAsync(stop.Token, "changed", "--base", "base")).Should().Be(Dispatched.SignalCode);

        Log.Should().Be("ui-mutation: stopped by a signal\n");
        repository.Calls.Should().BeEmpty();
        checkout.Reports.Commit.Should().Be("base");
    }

    [Fact]
    public async Task ASignalThatKillsStrykerJS_StopsTheRunBeforeItRecordsWhatStrykerJSWrote()
    {
        checkout.Baseline("{}", commit: "seed");
        using var stop = new CancellationTokenSource();
        scripts.Status = 143;
        scripts.Measures = () =>
        {
            Wrote();
            stop.Cancel();
        };

        (await RunAsync(stop.Token, "changed", "--all")).Should().Be(Dispatched.SignalCode);

        Log.Should().Be("ui-mutation: stopped by a signal\n");
        scripts.Runs.Should().ContainSingle();
        checkout.Reports.Commit.Should().Be("seed");
    }

    [Fact]
    public async Task AWallClockTimeout_IsRerunOnceOnItsSpanAndTheRerunsReportKept()
    {
        ChangedSinceALocalBaseline();
        var hitLimit = UiReports.Mutant("src/shared/a.ts", "Timeout", 5, reason: "Hit limit reached (302/300)");
        var rerun = UiReports.Of("src/shared/a.ts:4:2-4:8", UiReports.Mutant("src/shared/a.ts", "Killed", 4), hitLimit);
        Passes((UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), hitLimit), 0), (rerun, 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        scripts.Runs.Should().HaveCount(2);
        scripts.Runs[1].Should().Equal("--force", "--mutate", "src/shared/a.ts:4:2-4:8", "--concurrency", "1", "--timeoutFactor", "4", "--timeoutMS", "60000");
        Log.Should().Be("re-running the wall-clock timeouts once: src/shared/a.ts:4:3\n");
        rerun["config"] = UiReports.Of("src/**/*.ts")["config"]!.DeepClone();
        JsonNode.DeepEquals(Written, rerun).Should().BeTrue();
        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task ARunWithNoWallClockTimeout_RunsOnce()
    {
        ChangedSinceALocalBaseline();
        Passes((UiReports.Of("src/**/*.ts", UiReports.Mutant("src/shared/a.ts", "Timeout", 5, reason: "Hit limit reached (302/300)")), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Ran.Should().BeEmpty();
        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task ARerunThatWritesNoReport_KeepsTheFirstAndFails()
    {
        ChangedSinceALocalBaseline();
        var first = UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4));
        Passes((first, 0), (null, 1));

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        JsonNode.DeepEquals(Written, first).Should().BeTrue();
        checkout.Reports.Commit.Should().Be("head");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    public async Task ARerunThatLosesAMutant_KeepsTheFirstReportAndFails(int first, int exitCode)
    {
        ChangedSinceALocalBaseline();
        var report = UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), UiReports.Mutant("src/shared/b.ts", "Survived", 6));
        Passes((report, first), (UiReports.Of("src/shared/a.ts:4:2-4:8", UiReports.Mutant("src/shared/a.ts", "Killed", 4)), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(exitCode);

        Log.Should().Contain("the re-run's report holds other mutants than the first's; the first is kept\n");
        JsonNode.DeepEquals(Written, report).Should().BeTrue();
    }

    [Theory]
    [InlineData("src/shared/c.ts", "mutatorName", "BooleanLiteral")]
    [InlineData("src/shared/a.ts", "mutatorName", "ConditionalExpression")]
    [InlineData("src/shared/a.ts", "replacement", "false")]
    [InlineData("src/shared/a.ts", "location", "moved")]
    public async Task ARerunWhoseMutantDiffers_KeepsTheFirstReport(string file, string field, string value)
    {
        ChangedSinceALocalBaseline();
        var report = UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4));
        var other = UiReports.Mutant(file, "Killed", 4);
        if (field == "location")
            other.Mutant["location"]!["end"]!["column"] = 10;
        else
            other.Mutant[field] = value;
        Passes((report, 0), (UiReports.Of("src/shared/a.ts:4:2-4:8", other), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        JsonNode.DeepEquals(Written, report).Should().BeTrue();
    }

    [Fact]
    public async Task ARerunListingTheSameMutantsInAnotherOrder_IsKept()
    {
        ChangedSinceALocalBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), UiReports.Mutant("src/shared/b.ts", "Killed", 6)), 0),
            (UiReports.Of("src/shared/a.ts:4:2-4:8", UiReports.Mutant("src/shared/b.ts", "Killed", 6), UiReports.Mutant("src/shared/a.ts", "Killed", 4)), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Log.Should().NotContain("other mutants");
    }

    [Fact]
    public async Task AFailedFirstPass_KeepsItsStatusThoughTheRerunPasses()
    {
        ChangedSinceALocalBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4)), 2),
            (UiReports.Of("src/shared/a.ts:4:2-4:8", UiReports.Mutant("src/shared/a.ts", "Killed", 4)), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(2);
    }

    [Fact]
    public async Task ARerunThatFails_FailsTheRun()
    {
        ChangedSinceALocalBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4)), 0),
            (UiReports.Of("src/shared/a.ts:4:2-4:8", UiReports.Mutant("src/shared/a.ts", "Survived", 4)), 1));

        (await RunAsync("changed", "--base", "base")).Should().Be(1);
    }

    [Fact]
    public async Task AWallClockTimeoutThatRemains_FailsTheRun()
    {
        ChangedSinceALocalBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), WallClock("src/shared/b.ts", 6)), 0),
            (UiReports.Of("src/shared/a.ts:4:2-4:8", WallClock("src/shared/a.ts", 4), UiReports.Mutant("src/shared/b.ts", "Killed", 6)), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        Log.Should().EndWith("wall-clock timeouts remain, not detected: src/shared/a.ts:4:3\n");
        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task AWallClockTimeoutThatRemainsInAFailedRun_IsNamedAndTheRunKeepsItsStatus()
    {
        ChangedSinceALocalBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), UiReports.Mutant("src/shared/b.ts", "Survived", 6)), 2),
            (UiReports.Of("src/shared/a.ts:4:2-4:8", WallClock("src/shared/a.ts", 4), UiReports.Mutant("src/shared/b.ts", "Survived", 6)), 1));

        (await RunAsync("changed", "--base", "base")).Should().Be(2);

        Log.Should().EndWith("wall-clock timeouts remain, not detected: src/shared/a.ts:4:3\n");
    }

    /// <summary>A report of a.ts's mutants on <paramref name="mutants"/>' lines, killed by a.test.ts's test 1 or 2 after their test runs.</summary>
    /// <param name="mutants">Each mutant's line, status, killer (0 for none) and test runs.</param>
    private static string KilledBy(params (int Line, string Status, int Killer, int Tests)[] mutants) => new JsonObject
    {
        ["files"] = new JsonObject
        {
            ["src/shared/a.ts"] = new JsonObject
            {
                ["mutants"] = new JsonArray([.. mutants.Select(mutant => new JsonObject
                {
                    ["id"] = $"{mutant.Line}",
                    ["mutatorName"] = "BooleanLiteral",
                    ["replacement"] = "false",
                    ["status"] = mutant.Status,
                    ["killedBy"] = (JsonArray)(mutant.Killer == 0 ? [] : [$"{mutant.Killer}"]),
                    ["testsCompleted"] = mutant.Tests,
                    ["duration"] = 12.5,
                    ["location"] = new JsonObject
                    {
                        ["start"] = new JsonObject { ["line"] = mutant.Line, ["column"] = 3 },
                        ["end"] = new JsonObject { ["line"] = mutant.Line, ["column"] = 9 },
                    },
                })]),
            },
        },
        ["testFiles"] = new JsonObject
        {
            ["src/shared/a.test.ts"] = new JsonObject
            {
                ["tests"] = new JsonArray(new JsonObject { ["id"] = "1", ["name"] = "a > one" }, new JsonObject { ["id"] = "2", ["name"] = "a > two" }),
            },
        },
    }.ToJsonString();

    /// <summary><paramref name="report"/> with the mutant on <paramref name="line"/> reused, as StrykerJS reports one: without a duration.</summary>
    /// <param name="report">A report <see cref="KilledBy"/> made.</param>
    /// <param name="line">The mutant's line.</param>
    private static string Reused(string report, int line)
    {
        var json = JsonNode.Parse(report)!;
        json["files"]!["src/shared/a.ts"]!["mutants"]!.AsArray().Single(mutant => mutant!["id"]!.GetValue<string>() == $"{line}")!.AsObject().Remove("duration");
        return json.ToJsonString();
    }

    private static string Hint(int line, string killer)
        => $$"""{"file":"src/shared/a.ts","start":{"line":{{line - 1}},"column":2},"end":{"line":{{line - 1}},"column":8},"mutatorName":"BooleanLiteral","replacement":"false","killer":"src/shared/a.test.ts#{{killer}}"}""";

    [Fact]
    public async Task AChangedRun_IsRecordedWithTheMutantsItTestedAndItsRerunAsAStepOfItsOwn()
    {
        recorded.Environment.Remove("CI");
        ChangedSinceALocalBaseline();
        repository.ChangedInUi("base", "src/shared/a.test.ts");
        var timeout = WallClock("src/shared/a.ts", 4);
        var reused = UiReports.Mutant("src/shared/b.ts", "Killed", 6);
        var killed = UiReports.Mutant("src/shared/a.ts", "Killed", 4);
        var slow = WallClock("src/shared/a.ts", 12);
        var slowKilled = UiReports.Mutant("src/shared/a.ts", "Killed", 12);
        foreach (var (_, mutant) in new[] { timeout, killed, slow, slowKilled })
            mutant["duration"] = 7;
        var carried = UiReports.Mutant("src/shared/a.ts", "Killed", 9);
        carried.Mutant["duration"] = 9;
        var uncovered = UiReports.Mutant("src/shared/a.ts", "NoCoverage", 14);
        var errored = UiReports.Mutant("src/shared/a.ts", "RuntimeError", 16);
        var pending = UiReports.Mutant("src/shared/a.ts", "Pending", 18);
        scripts.Logs = "INFO DryRunExecutor Starting initial test run (vitest test runner).\nINFO DryRunExecutor Initial test run succeeded. Ran 2 tests\n";
        Passes((UiReports.Of("src/**/*.ts", timeout, slow, carried, reused, uncovered, errored, pending), 1), (UiReports.Of("src/shared/a.ts:4:2-4:8", killed, slowKilled, carried, reused, uncovered, errored, pending), 0));

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        var run = recorded.Run;
        run.Stack.Should().Be("ui");
        run.ExitCode.Should().Be(1);
        run.Steps.Should().HaveCount(2);
        run.Steps.Should().OnlyContain(step => step.Project == "Anichron.UI" && step.Whole == null);
        run.Steps.Select(step => (step.Kind, step.ExitCode)).Should().Equal(("mutation", 1), ("re-run", 0));
        run.Steps.Select(step => string.Join(' ', step.Files)).Should().Equal(
            "src/Anichron.UI/src/shared/a.ts src/Anichron.UI/src/shared/a.test.ts", "src/Anichron.UI/src/shared/a.ts:4:2-4:8 src/Anichron.UI/src/shared/a.ts:12:2-12:8");
        run.Steps[0].Results.Should().Equal(new FileResult("src/Anichron.UI/src/shared/a.ts", Killed: 1, 0, Uncovered: 1, TimedOut: 2, Errored: 1, 0, Seconds: 0.023, Pending: 1));
        run.Steps[1].Results.Should().Equal(new FileResult("src/Anichron.UI/src/shared/a.ts", Killed: 2, 0, 0, 0, 0, 0, Seconds: 0.014));
        scripts.Turns.Should().Equal(TurnKind.Short, TurnKind.Short);
        run.Steps[0].Phases.Select(phase => phase.Name).Should().Equal("start", "initial test run", "mutants");
        run.Steps.Should().OnlyContain(step => step.InitialRunFailure == null);
        recorded.Fingerprinted.Should().AllSatisfy(paths => paths.Should().Equal("src/Anichron.UI"));
        recorded.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task ARunOfEveryMutantThatWritesNoReport_IsRecordedAsWholeWithNoResults()
    {
        recorded.Environment.Remove("CI");
        var earlier = UiReports.Mutant("src/shared/a.ts", "Killed", 4);
        earlier.Mutant["duration"] = 7;
        checkout.Baseline(UiReports.Of("src/**/*.ts", earlier).ToJsonString());
        scripts.Status = 1;

        (await RunAsync("changed", "--all")).Should().Be(1);

        var step = recorded.Run.Steps.Should().ContainSingle().Subject;
        step.Whole.Should().Be("asked for with --all");
        scripts.Turns.Should().Equal(TurnKind.Sweep);
        step.Files.Should().BeEmpty();
        step.Results.Should().BeEmpty();
    }

    private const string failedTests =
        "ERROR DryRunExecutor One or more tests failed in the initial test run:\n\ta page shows\n\t\tno title\n\ta burst opens\n\t\tno frames\n";

    [Fact]
    public async Task AFailedInitialRun_IsSaidAndRecordedWithItsKindTestsAndSeed()
    {
        recorded.Environment.Remove("CI");
        scripts.Status = 1;
        scripts.Logs = failedTests;

        (await RunAsync("changed", "--all")).Should().Be(1);

        var seed = scripts.Seeds.Should().ContainSingle().Subject;
        recorded.Run.Steps.Should().ContainSingle().Which.InitialRunFailure
            .Should().BeEquivalentTo(new InitialRunFailure("failed tests", ["a page shows", "a burst opens"], seed));
        Log.Should().Be($"the initial test run failed: failed tests; a page shows; a burst opens; shuffle seed: {seed}\n");
    }

    [Fact]
    public async Task AShardsInitialRunOverItsTimeLimit_IsSaidWithItsSeed()
    {
        scripts.Status = 1;
        scripts.Logs = "ERROR DryRunExecutor Initial test run timed out!\n";

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(1);

        Log.Should().Be($"the initial test run failed: time limit; shuffle seed: {scripts.Seeds.Should().ContainSingle().Subject}\n");
    }

    [Fact]
    public async Task EachRun_ShufflesItsTestsAnew()
    {
        await RunAsync("changed", "--all");
        await RunAsync("changed", "--all");

        scripts.Seeds.Should().HaveCount(2).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task ARunWithoutABaseline_IsRecordedAsWhole_AndTakesASweepsTurn()
    {
        recorded.Environment.Remove("CI");
        repository.ChangedInUi("base", "src/shared/a.ts");

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        var step = recorded.Run.Steps.Should().ContainSingle().Subject;
        step.Whole.Should().Be("no baseline to start from");
        step.Files.Should().BeEmpty();
        scripts.Turns.Should().Equal(TurnKind.Sweep);
    }

    [Fact]
    public async Task AShard_IsNotRecorded()
    {
        recorded.Environment.Remove("CI");

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        recorded.Runs.Should().BeEmpty();
    }

    [Theory]
    [InlineData]
    [InlineData("--print", "--all")]
    public async Task AChangedRunThatStartsNoStryker_IsNotRecorded(params string[] arguments)
    {
        recorded.Environment.Remove("CI");

        (await RunAsync(["changed", "--base", "base", .. arguments])).Should().Be(0);

        recorded.Runs.Should().BeEmpty();
    }

    private static bool SameJson(string actual, string expected) => JsonNode.DeepEquals(JsonNode.Parse(actual), JsonNode.Parse(expected));

    [Fact]
    public async Task AChangedRun_HandsStrykerTheKillersOfTheBaselineItStartsFrom()
    {
        checkout.Baseline(KilledBy((4, "Killed", 2, 3), (5, "Survived", 0, 2), (6, "Killed", 1, 1)), commit: "base");
        repository.ChangedInUi("base", "src/shared/a.ts");
        var handed = "";
        scripts.Measures = () => handed = checkout.Hints;

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        SameJson(handed, $"[{Hint(4, "a > two")},{Hint(6, "a > one")}]").Should().BeTrue(handed);
    }

    [Fact]
    public async Task AChangedRunOfEveryMutant_StillTakesTheLocalBaselinesKillersFirst()
    {
        checkout.Baseline(KilledBy((4, "Killed", 2, 3)));
        var handed = "";
        scripts.Measures = () => handed = checkout.Hints;

        (await RunAsync("changed", "--all")).Should().Be(0);

        SameJson(handed, $"[{Hint(4, "a > two")}]").Should().BeTrue(handed);
    }

    [Fact]
    public async Task AChangedRunWithoutABaseline_HandsStrykerNoHints()
    {
        repository.ChangedInUi("base", "src/shared/a.ts");
        checkout.Write("reports/hints.json", $"[{Hint(4, "a > two")}]");
        var handed = "";
        scripts.Measures = () => handed = checkout.Hints;

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        handed.Should().Be("<missing>");
    }

    [Fact]
    public async Task AConfigNamingNoHintsFile_StopsTheRunBeforeStryker()
    {
        ChangedSinceALocalBaseline();
        checkout.Write("stryker.config.json", /*lang=json,strict*/ "{\"mutate\":[\"src/**/*.ts\"]}");

        (await RunAsync("changed", "--base", "base")).Should().Be(1);

        Log.Should().Be("ui-mutation: src/Anichron.UI/stryker.config.json names no killerFirst.hints\n");
        scripts.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task APrintedRun_WritesNoHints()
    {
        ChangedSinceALocalBaseline();

        (await RunAsync("changed", "--base", "base", "--print")).Should().Be(0);

        checkout.Hints.Should().Be("<missing>");
    }

    [Fact]
    public async Task AChangedRun_SaysHowManyHintedMutantsTheirHintAloneKilled()
    {
        checkout.Baseline(KilledBy((4, "Killed", 2, 3), (5, "Killed", 1, 1), (6, "Killed", 1, 1), (7, "Killed", 2, 1), (9, "Killed", 2, 1)), commit: "base");
        repository.ChangedInUi("base", "src/shared/a.ts");
        scripts.Measures = () => Wrote(Reused(
            KilledBy((4, "Killed", 2, 1), (5, "Killed", 1, 4), (6, "Survived", 0, 2), (7, "Killed", 1, 1), (8, "Killed", 1, 1), (9, "Killed", 2, 1)), 9));

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Log.Should().Be("killed by their hinted test alone: 1 of 4 hinted mutants\n");
    }

    [Fact]
    public async Task AChangedRunWithNoHintedMutant_SaysNothingOfHints()
    {
        checkout.Baseline(KilledBy((5, "Survived", 0, 2)), commit: "base");
        repository.ChangedInUi("base", "src/shared/a.ts");
        scripts.Measures = () => Wrote(KilledBy((5, "Killed", 1, 1)));

        (await RunAsync("changed", "--base", "base")).Should().Be(0);

        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task AShard_CountsNoHintedMutantOfAFileItDoesNotOwn()
    {
        checkout.Baseline(KilledBy((4, "Killed", 2, 3)));
        checkout.Write("reports/hints.json", $"[{Hint(4, "a > two")}]");
        scripts.Measures = () => Wrote(KilledBy((4, "Killed", 2, 1)));

        (await RunAsync("shard", "2", WritePlan(2, false, "src/shared/b.ts"))).Should().Be(0);

        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task AShard_RunsWithThePlansHintsAndSaysHowManyItsHintsKilled()
    {
        checkout.Baseline(KilledBy((4, "Killed", 2, 3)));
        var hints = $"[{Hint(4, "a > two")},{Hint(9, "a > one")}]";
        checkout.Write("reports/hints.json", hints);
        var handed = "";
        scripts.Measures = () =>
        {
            handed = checkout.Hints;
            Wrote(KilledBy((4, "Killed", 2, 1)));
        };

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        handed.Should().Be(hints);
        Log.Should().Be("killed by their hinted test alone: 1 of 1 hinted mutants\n");
    }

    [Fact]
    public async Task AShard_StartsFromTheFilesBesideItsPlan()
    {
        var path = checkout.Scratch("handed/plan.json");
        new PlanFile(1, UiCheckout.Mutate, [], Full: false)
        {
            Carries = ["src/Anichron.UI/reports/hints.json", "src/Anichron.UI/reports/stryker-incremental.json"],
        }.Write(path, null);
        var beside = Directory.CreateDirectory(checkout.Scratch("handed/src/Anichron.UI/reports")).FullName;
        File.Copy(checkout.Paths.Config, Path.Combine(beside, "hints.json"));
        File.Copy(checkout.Paths.Config, Path.Combine(beside, "stryker-incremental.json"));
        checkout.Write("reports/hints.json", "stale");
        var (hints, seed) = ("", "");
        scripts.Measures = () => (hints, seed) = (checkout.Hints, checkout.Read("reports/stryker-incremental.json"));

        (await RunAsync("shard", "1", path)).Should().Be(0);

        hints.Should().Be(checkout.Read("stryker.config.json"));
        seed.Should().Be(hints);
    }

    [Fact]
    public async Task ShardTwo_MutatesExactlyItsFilesAndKeepsABaselineWhoseCommitIsUnknown()
    {
        checkout.Baseline(/*lang=json,strict*/ "{\"from\":\"local\"}");
        var kept = false;
        var pinned = DateTime.MaxValue;
        scripts.Measures = () => (kept, pinned) = (checkout.Reports.Exists, BaselineTime);

        (await RunAsync("shard", "2", WritePlan(2, false, "src/shared/b.ts"))).Should().Be(0);

        Ran.Should().Equal("--mutate", "src/shared/b.ts");
        Log.Should().BeEmpty();
        kept.Should().BeTrue();
        pinned.Should().Be(DateTime.UnixEpoch);
    }

    [Theory]
    [InlineData("3", "--mutate", "src/shared/a.ts")]
    [InlineData("1", "--mutate", "src/**/*.ts,src/app/router.tsx,!src/**/*.test.ts,!src/**/*.d.ts,!src/i18n/locales/**,!src/shared/b.ts,!src/shared/a.ts")]
    public async Task AShardOfThree_MutatesItsShareOfTheFiles(string shard, params string[] ran)
    {
        checkout.Write("src/shared/a.ts", "export const a = 1;\n");
        checkout.Write("src/shared/b.ts", "export const b = 1;\n");
        var path = checkout.Scratch("plan.json");
        new PlanFile(3, UiCheckout.Mutate, [["src/shared/b.ts"], ["src/shared/a.ts"]], Full: false).Write(path, null);

        (await RunAsync("shard", shard, path)).Should().Be(0);

        Ran.Should().Equal(ran);
    }

    [Theory]
    [InlineData(1, "src/shared/a.ts:4:2-4:8")]
    [InlineData(2, "src/shared/b.ts:6:2-6:8")]
    public async Task AShard_RerunsOnlyItsOwnFilesWallClockTimeoutsAndKeepsItsMutateList(int shard, string span)
    {
        var plan = WritePlan(2, false, "src/shared/b.ts");
        var mutate = PlanFile.Read(plan).MutateOf(shard);
        var first = UiReports.Of("src/**/*.ts", WallClock("src/shared/a.ts", 4), WallClock("src/shared/b.ts", 6));
        first["config"]!["mutate"] = new JsonArray([.. mutate.Select(entry => JsonValue.Create(entry))]);
        Passes((first, 0), (UiReports.Of(span, WallClock("src/shared/a.ts", 4), WallClock("src/shared/b.ts", 6)), 0));

        (await RunAsync("shard", $"{shard}", plan)).Should().Be(0);

        scripts.Runs.Should().HaveCount(2);
        scripts.Runs[1][2].Should().Be(span);
        JsonNode.DeepEquals(Written!["config"], first["config"]).Should().BeTrue();
    }

    [Fact]
    public async Task AShardOfAFullPlan_DropsTheBaselineAndRunsEveryMutant()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");

        (await RunAsync("shard", "2", WritePlan(2, true, "src/shared/b.ts"))).Should().Be(0);

        Ran.Should().Equal("--force", "--mutate", "src/shared/b.ts");
        Log.Should().BeEmpty();
        Directory.EnumerateFiles(checkout.Paths.Reports).Should().BeEmpty();
    }

    [Fact]
    public async Task AShardOfAFullPlan_RecordsHeadAndItsSetup()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");
        scripts.Measures = () => Wrote();

        (await RunAsync("shard", "2", WritePlan(2, true, "src/shared/b.ts"))).Should().Be(0);

        checkout.Reports.Commit.Should().Be("head");
        checkout.Reports.Setup.Should().Be("fingerprint-head");
    }

    [Fact]
    public async Task AShardFromASeedUnderAnotherSetup_SaysSo()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");

        await RunAsync("shard", "1", WritePlan(1));

        Log.Should().StartWith("the measurement setup changed since the baseline's commit: stryker/static-leaks.ts");
    }

    [Fact]
    public async Task ARefusedShard_RunsNothing()
    {
        (await RunAsync("shard", "3", WritePlan(2, false, "src/shared/b.ts"))).Should().Be(1);

        Log.Should().Be("ui-mutation: shard 3 is not one of the plan's 2\n");
        Output.Should().BeEmpty();
        scripts.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task AShardWhoseRunWroteItsFile_RecordsItAndPassesForTheMergeToJudge()
    {
        scripts.Measures = () => Wrote();
        scripts.Status = 2;

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        Log.Should().Be("Stryker exited 2; the merge of the shards decides the gate\n");
        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task AShardFromADriftedSeed_RecordsTheSeeds()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");
        scripts.Measures = () => Wrote();

        await RunAsync("shard", "1", WritePlan(1));

        checkout.Reports.Commit.Should().Be("seed");
    }

    [Fact]
    public async Task AShardsRun_StreamsStrykersOutputAndRecordsWhatItReTested()
    {
        scripts.Measures = () => Wrote();
        scripts.Logs = "Incremental report:\n\tResult:\t\t3 of 10 mutant result(s) are reused.\n";

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        Output.Should().Be(scripts.Logs);
        checkout.Reports.ReTests.Should().Be(7);
    }

    [Theory]
    [InlineData("Found 1 mutant\n", 7)]
    [InlineData("9 of 10 mutant result(s) are reused.\n", 1)]
    public async Task AShardsRerun_RecordsTheLastCountAPassLogged(string rerun, int reTests)
    {
        var timeout = WallClock("src/shared/a.ts", 4);
        scripts.Measures = () =>
        {
            Wrote(UiReports.Of("src/**/*.ts", timeout).ToJsonString());
            scripts.Logs = scripts.Runs.Count == 1 ? "3 of 10 mutant result(s) are reused.\n" : rerun;
        };

        await RunAsync("shard", "1", WritePlan(1));

        scripts.Runs.Should().HaveCount(2);
        checkout.Reports.ReTests.Should().Be(reTests);
    }

    [Fact]
    public async Task AShardsRunThatLoggedNoReuse_RecordsNoReTests()
    {
        checkout.Baseline("{}");
        checkout.Reports.RecordReTests(7);
        scripts.Measures = () => Wrote();
        scripts.Logs = "Found 10 mutants\n";

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        checkout.Reports.ReTests.Should().BeNull();
    }

    [Fact]
    public async Task AShardWhoseRunPassed_SaysNothing()
    {
        scripts.Measures = () => Wrote();

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(0);

        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task AShardWhoseRunWroteNoBaseline_LeavesNoneAndFails()
    {
        checkout.Baseline("{}", commit: "base", setup: "base");
        scripts.Status = 1;

        (await RunAsync("shard", "1", WritePlan(1))).Should().Be(1);

        Directory.EnumerateFiles(checkout.Paths.Reports).Should().BeEmpty();
        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task Plan_WritesThePlanWhereAsked()
    {
        repository.Changed["base"] = ["README.md"];

        (await RunAsync("plan", "--base", "base", checkout.Scratch("plan.json"))).Should().Be(0);

        Output.Should().Be("nothing changed under src/Anichron.UI since base; nothing to mutate\n");
        File.Exists(checkout.Scratch("plan.json")).Should().BeTrue();
    }

    [Fact]
    public async Task PlanForPullRequestZero_PlansAFullSweep()
    {
        (await RunAsync("plan", "--pr", "0", checkout.Scratch("plan.json"))).Should().Be(0);

        PlanFile.Read(checkout.Scratch("plan.json")).Full.Should().BeTrue();
    }

    [Theory]
    [InlineData("usage: scripts/tools.sh ui-mutation plan [--base <ref>] [--pr <number>] <plan>", "--pr", "7")]
    [InlineData("one plan only: second.json", "first.json", "second.json")]
    [InlineData("--pr takes a number: seven", "--pr", "seven", "plan.json")]
    [InlineData("unknown argument: --all", "--all", "plan.json")]
    public async Task ABadPlanCall_IsAUsageError(string message, params string[] arguments)
    {
        (await RunAsync(["plan", .. arguments])).Should().Be(2);

        Log.Should().Be($"ui-mutation: {message}\n");
    }

    [Fact]
    public async Task Merge_MergesTheShards()
    {
        (await RunAsync("merge", WritePlan(0), checkout.Scratch("shards"), checkout.Scratch("out"))).Should().Be(0);

        Output.Should().Be("the plan lists no shard; nothing to mutate\n");
    }

    [Fact]
    public async Task ARefusedMerge_ExitsOne()
    {
        (await RunAsync("merge", WritePlan(1), checkout.Scratch("shards"), checkout.Scratch("out"))).Should().Be(1);

        Log.Should().Be("ui-mutation: merge refused: shard 1 wrote no report\n");
    }

    [Theory]
    [InlineData(3, 3, 100, 0, "100", "")]
    [InlineData(2, 3, 100, 1, "66.67", "below the break threshold, 100%\n")]
    [InlineData(2, 3, 66.67, 0, "66.67", "")]
    [InlineData(4, 5, 80.5, 1, "80", "below the break threshold, 80.5%\n")]
    public async Task TheGate_HoldsTheScoreToTheReportsBreakThreshold(int detected, int total, double floor, int exitCode, string score, string said)
    {
        var json = StrykerReports.Of([.. "Killed".Times(detected), .. "Survived".Times(total - detected)]);
        json["thresholds"]!["break"] = floor;
        var report = checkout.Write("reports/merged.json", json.ToJsonString());

        (await RunAsync("gate", report)).Should().Be(exitCode);

        Output.Should().Be($"UI mutation score: {score}% ({detected} of {total} detected)\n");
        Log.Should().Be(said);
    }

    [Fact]
    public async Task TheGate_CountsAWallClockTimeoutAsNotDetected()
    {
        var report = checkout.Write("reports/merged.json", UiReports.Of(
            "src/**/*.ts",
            UiReports.Mutant("src/a.ts", "Killed", 3),
            WallClock("src/a.ts", 4),
            UiReports.Mutant("src/a.ts", "Timeout", 5, reason: "Hit limit reached (302/300)")).ToJsonString());

        (await RunAsync("gate", report)).Should().Be(1);

        Output.Should().Be("UI mutation score: 66.67% (2 of 3 detected)\n");
        Log.Should().Be("wall-clock timeouts, counted as not detected: src/a.ts:4:3\nbelow the break threshold, 100%\n");
    }

    [Fact]
    public async Task TheGate_RefusesWhatTheTallyRefuses()
    {
        var report = checkout.Write("reports/merged.json", StrykerReports.Of("Killed", "Pending").ToJsonString());

        (await RunAsync("gate", report)).Should().Be(1);

        Log.Should().StartWith($"ui-mutation: {report} has 1 pending mutant(s)");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task TheGate_RefusesAnErroredMutant_NamingIt()
    {
        var report = checkout.Write("reports/merged.json", UiReports.Of(
            "src/**/*.ts",
            UiReports.Mutant("src/a.ts", "Killed", 3),
            UiReports.Mutant("src/a.ts", "RuntimeError", 4, reason: "Test runner crashed.\n    at String (<anonymous>)")).ToJsonString());

        (await RunAsync("gate", report)).Should().Be(1);

        Log.Should().Be(
            $"ui-mutation: {report} has 1 errored mutant(s) — each ended in an error, not a test result, so no test is known to detect it:\n"
            + "ui-mutation:   src/a.ts:4 BooleanLiteral: Test runner crashed.\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task TheGate_RefusesAReportWithoutABreakThreshold()
    {
        var json = StrykerReports.Of("Killed");
        json["thresholds"] = new JsonObject();
        var report = checkout.Write("reports/merged.json", json.ToJsonString());

        (await RunAsync("gate", report)).Should().Be(1);

        Log.Should().Be($"ui-mutation: {report} has no thresholds.break\n");
    }

    [Fact]
    public async Task Promote_PrintsTheOutputsAndTheReason()
    {
        (await RunAsync("promote")).Should().Be(0);

        Output.Should().Be("baseline=missing\nfull=true\nmeasure=false\n");
        Log.Should().Be("no usable ui-mutation-pr-tree and no baseline from master\n");
    }

    [Fact]
    public async Task AChangedRun_KeepsItsPassesTurnsTogether_AndAPrintedPlanNone()
    {
        ChangedSinceALocalBaseline();

        await RunAsync("changed", "--base", "base", "--print");
        expecting.Works.Should().Be(0);
        await RunAsync("changed", "--base", "base");

        expecting.Works.Should().Be(1);
        scripts.Runs.Should().ContainSingle();
    }

    /// <summary>The red baseline as <c>promote</c> places it, measured on <c>base</c>; no UI file changed since.</summary>
    private void PlacedRedBaseline() => checkout.Baseline(UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Killed", 1)).ToJsonString(), commit: "base");

    [Fact]
    public async Task ARunFromTheRedBaseline_RunsThoughNoUiFileChanged()
    {
        PlacedRedBaseline();
        var green = UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Killed", 1), UiReports.Mutant("src/a.ts", "Killed", 2));
        Passes((green, 0));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(0);

        Ran.Should().BeEmpty();
        Log.Should().BeEmpty();
        JsonNode.DeepEquals(Written, green).Should().BeTrue();
    }

    [Theory]
    [InlineData("Survived", 1)]
    [InlineData("RuntimeError", 0)]
    [InlineData("NoCoverage", 0)]
    public async Task ARunFromTheRedBaselineThatLeavesAMutantUndetected_FailsNamingItAndKeepsItsResult(string status, int stryker)
    {
        PlacedRedBaseline();
        var red = UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Killed", 1), UiReports.Mutant("src/a.ts", status, 2));
        Passes((red, stryker));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(1);

        Log.Should().Be($"mutants left undetected:\n  src/a.ts:2 BooleanLiteral: {status}\n");
        JsonNode.DeepEquals(Written, red).Should().BeTrue();
    }

    [Fact]
    public async Task ARunFromTheRedBaselineWhoseRerunDetectsWhatTheFirstPassDidNot_Passes()
    {
        PlacedRedBaseline();
        Passes(
            (UiReports.Of("src/**/*.ts", WallClock("src/a.ts", 2), UiReports.Mutant("src/a.ts", "Survived", 3)), 1),
            (UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Killed", 2), UiReports.Mutant("src/a.ts", "Killed", 3)), 0));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(0);

        Log.Should().NotContain("undetected");
    }

    [Fact]
    public async Task ARunFromTheRedBaselineWhoseWallClockTimeoutRemains_FailsNamingIt()
    {
        PlacedRedBaseline();
        var timedOut = UiReports.Of("src/**/*.ts", WallClock("src/a.ts", 2));
        Passes((timedOut, 0), (timedOut, 0));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(1);

        Log.Should().EndWith("mutants left undetected:\n  src/a.ts:2 BooleanLiteral: Timeout\n");
    }

    [Fact]
    public async Task ARunFromTheRedBaselineThatDidNotFinish_Fails()
    {
        PlacedRedBaseline();
        Passes((UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", "Killed", 1), UiReports.Mutant("src/a.ts", "Pending", 2)), 0));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(1);

        Log.Should().Contain("has 1 pending mutant(s)");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    public async Task ARunFromTheRedBaselineThatWroteNoResult_FailsAndLeavesNoFileToPublish(int stryker, int exitCode)
    {
        PlacedRedBaseline();
        Passes((null, stryker));

        (await RunAsync("changed", "--base", "base", "--red")).Should().Be(exitCode);

        checkout.Reports.Exists.Should().BeFalse();
    }

    [Theory]
    [InlineData("Survived", "red=true\n")]
    [InlineData("Killed", "red=false\n")]
    [InlineData("Pending", "red=false\n")]
    public async Task Red_SaysWhetherTheReportIsARedBaseline(string status, string said)
    {
        Wrote(UiReports.Of("src/**/*.ts", UiReports.Mutant("src/a.ts", status, 1)).ToJsonString());

        (await RunAsync("red", checkout.Reports.Report)).Should().Be(0);

        Output.Should().Be(said);
    }

    [Fact]
    public async Task Red_OfNoReport_IsFalse()
    {
        (await RunAsync("red", checkout.Reports.Report)).Should().Be(0);

        Output.Should().Be("red=false\n");
    }
}
