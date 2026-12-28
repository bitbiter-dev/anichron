using Anichron.Tools.Reports;
using Anichron.Tools.Tests.Unit.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Reports;

public sealed class MutationReportCommandTests : IDisposable
{
    private const string Viewer = "<html>viewer</html>\n";
    private readonly ScratchDirectory root = new();
    private readonly StringWriter output = new();
    private readonly StringWriter log = new();
    private Func<string> checkout;

    public MutationReportCommandTests()
    {
        checkout = () => root.Path;
        Directory.CreateDirectory(Path.Combine(root.Path, "scripts"));
        File.WriteAllText(Path.Combine(root.Path, "scripts", "mutation-viewer.html"), Viewer);
    }

    public void Dispose()
    {
        output.Dispose();
        log.Dispose();
        root.Dispose();
    }

    private string Output => output.ToString().ReplaceLineEndings("\n");

    private string Log => log.ToString().ReplaceLineEndings("\n");

    private static JsonObject Core => JsonNode.Parse(/*lang=json,strict*/ """
        {
          "schemaVersion": "2",
          "thresholds": { "high": 100, "low": 100 },
          "projectRoot": "/repo/src/Core",
          "files": {
            "/repo/src/Core/Queue.cs": {
              "language": "cs",
              "mutants": [
                { "id": "7", "status": "Killed", "killedBy": ["t-queue"] },
                { "id": "8", "status": "Survived" }
              ]
            }
          },
          "testFiles": {
            "/repo/src/Core.Tests.Unit/QueueTests.cs": { "language": "cs", "tests": [ { "id": "t-queue", "name": "Enqueue" } ] },
            "/repo/src/Worker.Tests.Unit/SharedTests.cs": { "language": "cs", "tests": [ { "id": "t-shared", "name": "Uses" } ] }
          }
        }
        """)!.AsObject();

    private static JsonObject Worker => JsonNode.Parse(/*lang=json,strict*/ """
        {
          "schemaVersion": "2",
          "thresholds": { "high": 100, "low": 100 },
          "projectRoot": "/repo/src/Worker",
          "files": {
            "/repo/src/Worker/Executor.cs": { "language": "cs", "mutants": [ { "id": "7", "status": "Timeout" } ] }
          },
          "testFiles": {
            "/repo/src/Worker.Tests.Unit/SharedTests.cs": {
              "language": "cs",
              "tests": [ { "id": "t-shared", "name": "Uses" }, { "id": "t-exec", "name": "Executes" } ]
            }
          }
        }
        """)!.AsObject();

    private static JsonObject Mutant(string id, string status, int line, string mutator, string? reason = null)
    {
        var mutant = new JsonObject
        {
            ["id"] = id,
            ["status"] = status,
            ["mutatorName"] = mutator,
            ["location"] = new JsonObject
            {
                ["start"] = new JsonObject { ["line"] = line, ["column"] = 5 },
                ["end"] = new JsonObject { ["line"] = line, ["column"] = 9 },
            },
        };
        if (reason is not null)
            mutant["statusReason"] = reason;
        return mutant;
    }

    private static JsonObject WithMutants(params JsonObject[] mutants)
    {
        var report = StrykerReports.Of();
        report["files"] = new JsonObject { ["src/a.ts"] = new JsonObject { ["language"] = "typescript", ["mutants"] = new JsonArray(mutants) } };
        return report;
    }

    private string Write(string name, JsonNode report) => Write(name, report.ToJsonString());

    private string Write(string name, string text)
    {
        var path = Path.Combine(root.Path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<int> RunAsync(params string[] arguments)
    {
        var found = Substitute.For<ICheckout>();
        found.TopLevelAsync(Arg.Any<CancellationToken>()).Returns(_ => checkout());
        try
        {
            return await new MutationReportCommand(found, output, log).RunAsync(arguments, CancellationToken.None);
        }
        catch (ToolStopException stop)
        {
            await log.WriteLineAsync(stop.Message);
            return stop.ExitCode;
        }
    }

    private async Task<JsonObject> MergedAsync(params JsonObject[] reports)
    {
        output.GetStringBuilder().Clear();
        (await RunAsync(["merge", .. reports.Select((report, index) => Write($"merge-{index}.json", report))])).Should().Be(0, Log);
        return JsonNode.Parse(Output)!.AsObject();
    }

    private static JsonObject With(JsonObject report, Action<JsonObject> change)
    {
        change(report);
        return report;
    }

    private static IEnumerable<string> Ids(JsonObject merged)
        => merged["files"]!.AsObject().SelectMany(file => file.Value!["mutants"]!.AsArray().Select(mutant => $"{mutant!["id"]}:{mutant["status"]}"));

    // Usage

    [Theory]
    [InlineData]
    [InlineData("tally")]
    [InlineData("tally", "a.json", "b.json")]
    [InlineData("summary")]
    [InlineData("summary", "a.json", "--everything")]
    [InlineData("badge")]
    [InlineData("compare", "a.json")]
    [InlineData("merge")]
    [InlineData("merge-parts", "[]", "parts")]
    [InlineData("artifacts", "now")]
    [InlineData("retest-args", "a.json")]
    [InlineData("retest-args", "a.json", "--project")]
    [InlineData("retest", "a.json")]
    public async Task AnUnknownCommandOrArguments_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        Log.Should().StartWith("usage: mutation-report tally <report> | summary <report> [--allow-empty] [--enforce] | badge <report> | compare <a> <b> | merge <report>... | merge-parts");
        Output.Should().BeEmpty();
    }

    // Tally

    [Fact]
    public async Task Tally_PrintsTheCountsAndTheScore()
    {
        (await RunAsync("tally", Write("r.json", StrykerReports.Of("Killed", "Killed", "Killed", "Survived")))).Should().Be(0);

        Output.Should().Be(/*lang=json,strict*/ "{\"detected\":3,\"total\":4,\"score\":75}\n");
    }

    [Fact]
    public async Task Tally_CountsTimeoutsAsDetected_AndLeavesOutWhatWasNotTested()
    {
        var report = Write("r.json", StrykerReports.Of("Timeout", "Killed", "NoCoverage", "Ignored", "CompileError"));

        (await RunAsync("tally", report)).Should().Be(0);

        Output.Should().Be(/*lang=json,strict*/ "{\"detected\":2,\"total\":3,\"score\":66.67}\n");
    }

    [Fact]
    public async Task TheScore_RoundsHalfAwayFromZero()
    {
        (await RunAsync("tally", Write("r.json", StrykerReports.Of(["Killed", .. "Survived".Times(3999)])))).Should().Be(0);

        Output.Should().Contain("\"score\":0.03");
    }

    [Fact]
    public async Task Tally_NeedsNoThresholds()
    {
        var report = StrykerReports.Of("Killed", "Survived");
        report.Remove("thresholds");

        (await RunAsync("tally", Write("r.json", report))).Should().Be(0);

        Output.Should().Contain("\"score\":50");
    }

    [Fact]
    public async Task Tally_RefusesAnUnfinishedRun()
    {
        var report = Write("r.json", StrykerReports.Of("Killed", "Killed", "Pending", "Pending"));

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().Be($"{report} has 2 pending mutant(s) — the run did not finish, so any score would read better than reality\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Tally_RefusesErroredMutants_NamingEach()
    {
        var report = Write("r.json", WithMutants(
            Mutant("1", "Killed", 3, "BooleanLiteral"),
            Mutant("2", "RuntimeError", 7, "StringLiteral", "Test runner crashed.\n    at String (<anonymous>)"),
            Mutant("3", "RuntimeError", 9, "OptionalChaining")));

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().Be(
            $"{report} has 2 errored mutant(s) — each ended in an error, not a test result, so no test is known to detect it:\n"
            + "  src/a.ts:7 StringLiteral: Test runner crashed.\n"
            + "  src/a.ts:9 OptionalChaining: no reason given\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Tally_NamesAnUnfinishedRunBeforeItsErroredMutants()
    {
        var report = Write("r.json", WithMutants(
            Mutant("1", "Pending", 3, "BooleanLiteral"),
            Mutant("2", "RuntimeError", 7, "StringLiteral")));

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().StartWith($"{report} has 1 pending mutant(s)");
    }

    [Fact]
    public async Task SummaryAllowingEmpty_RefusesErroredMutantsBesideIgnoredOnes()
    {
        var report = Write("r.json", WithMutants(
            Mutant("1", "Ignored", 3, "BooleanLiteral"),
            Mutant("2", "RuntimeError", 7, "StringLiteral")));

        (await RunAsync("summary", report, "--allow-empty")).Should().Be(1);

        Log.Should().StartWith($"{report} has 1 errored mutant(s)");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Tally_RefusesARunThatDetectedNothingDetectable()
    {
        var report = Write("r.json", StrykerReports.Of("Ignored", "CompileError"));

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().Be($"no detectable mutants in {report} — refusing to report a number\n");
    }

    [Fact]
    public async Task AMissingReport_IsNamed()
    {
        var report = Path.Combine(root.Path, "missing.json");

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().Be($"report not found: {report}\n");
    }

    [Fact]
    public async Task AReportThatIsNoJson_IsRefused()
    {
        var report = Write("r.json", "{ \"files\": ");

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().StartWith($"{report} is not JSON: ");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ "[]")]
    [InlineData(/*lang=json,strict*/ "{}")]
    [InlineData(/*lang=json,strict*/ "{\"files\":[]}")]
    [InlineData(/*lang=json,strict*/ "{\"files\":{\"a.cs\":{}}}")]
    [InlineData(/*lang=json,strict*/ "{\"files\":{\"a.cs\":{\"mutants\":[{\"id\":\"1\"}]}}}")]
    [InlineData(/*lang=json,strict*/ "{\"files\":{\"a.cs\":{\"mutants\":[{\"id\":\"1\",\"status\":\"Killed\"}]},\"b.cs\":null}}")]
    [InlineData(/*lang=json,strict*/ "{\"files\":{\"a.cs\":{\"mutants\":[null]}}}")]
    public async Task AReportOfAnotherShape_IsRefused(string text)
    {
        var report = Write("r.json", text);

        (await RunAsync("tally", report)).Should().Be(1);

        Log.Should().Be($"{report} is not a Stryker report: every file needs mutants, each with a status\n");
    }

    // Summary

    [Fact]
    public async Task Summary_SaysTheScore()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of("Killed", "Survived", "Timeout")))).Should().Be(0);

        Output.Should().StartWith("### Mutation score, all projects: 66.67% (2 of 3 detected)\n");
    }

    [Theory]
    [InlineData]
    [InlineData("--allow-empty")]
    public async Task Summary_ListsWhatNoTestDetected(params string[] options)
    {
        var report = Write("r.json", WithMutants(
            Mutant("1", "Killed", 3, "Boolean mutation"),
            Mutant("2", "Survived", 7, "Negate expression", "No test failed"),
            Mutant("3", "Timeout", 8, "Boolean mutation"),
            Mutant("4", "NoCoverage", 9, "String mutation"),
            Mutant("5", "Ignored", 10, "Boolean mutation"),
            Mutant("6", "CompileError", 11, "Boolean mutation")));

        (await RunAsync(["summary", report, .. options])).Should().Be(0);

        Output.Should().Be(
            "### Mutation score, all projects: 50% (2 of 4 detected)\n\n"
            + "| Undetected mutant | Mutator | Status |\n"
            + "|---|---|---|\n"
            + "| src/a.ts:7 | Negate expression | Survived |\n"
            + "| src/a.ts:9 | String mutation | NoCoverage |\n");
    }

    [Fact]
    public async Task Summary_ListsNothingWhenEveryMutantIsDetected()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of("Killed", "Ignored")), "--allow-empty")).Should().Be(0);

        Output.Should().Be("### Mutation score, all projects: 100% (1 of 1 detected)\n");
    }

    [Theory]
    [InlineData("--enforce")]
    [InlineData("--allow-empty", "--enforce")]
    public async Task AnEnforcedSummary_FailsOnAMutantNoTestDetected_OnceItIsPrinted(params string[] options)
    {
        (await RunAsync(["summary", Write("r.json", StrykerReports.Of("Killed", "Survived", "NoCoverage")), .. options])).Should().Be(1);

        Output.Should().StartWith("### Mutation score, all projects: 33.33% (1 of 3 detected)\n\n| Undetected mutant |");
        Log.Should().Be("2 mutant(s) no test detected; the gate is 100%\n");
    }

    [Theory]
    [InlineData("Killed", "Timeout")]
    [InlineData("Ignored", "CompileError")]
    public async Task AnEnforcedSummary_PassesWithNothingUndetected(params string[] statuses)
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of(statuses)), "--allow-empty", "--enforce")).Should().Be(0);

        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task SummaryAllowingEmpty_SaysTheChangedFilesHoldNoMutants()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of("Ignored")), "--allow-empty")).Should().Be(0);

        Output.Should().Be("### Mutation: the changed files hold no mutants\n");
    }

    [Fact]
    public async Task SummaryAllowingEmpty_StillRefusesAnUnfinishedRun()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of("Pending")), "--allow-empty")).Should().Be(1);

        Log.Should().Contain("1 pending mutant(s)");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task SummaryAllowingEmpty_RefusesAnUnfinishedRunBesideIgnoredMutants()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of("Ignored", "Pending")), "--allow-empty")).Should().Be(1);

        Log.Should().Contain("1 pending mutant(s)");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Summary_RefusesAReportWithoutMutants()
    {
        (await RunAsync("summary", Write("r.json", StrykerReports.Of()))).Should().Be(1);

        Log.Should().StartWith("no detectable mutants");
    }

    // Retest

    private const string Crash = "The test host crashed | while testing this mutant.\n   at Host";

    private static JsonObject Project(params JsonObject[] mutants)
    {
        var report = WithMutants([.. mutants.Select(mutant => With(mutant, named => named["replacement"] = "false"))]);
        report["projectRoot"] = "/repo/src/Anichron.API";
        return report;
    }

    private static JsonObject Errored(int line = 7) => Mutant("2", "RuntimeError", line, "Negate expression", Crash);

    private string Retested => Write("reports/r.json", Project(Mutant("1", "Killed", 3, "Boolean mutation"), Errored()));

    private string MarkdownSummary => File.ReadAllText(Path.Combine(root.Path, "reports", "r.md"));

    private string Status(string report, int index)
        => JsonNode.Parse(File.ReadAllText(Path.Combine(root.Path, report)))!["files"]!["src/a.ts"]!["mutants"]![index]!["status"]!.ToString();

    [Fact]
    public async Task RetestArgs_PrintsTheRetestsArguments_OnePerLine()
    {
        var source = Write("a.cs", "a && b;\n");
        var report = StrykerReports.Of();
        report["files"] = new JsonObject { [source] = new JsonObject { ["mutants"] = new JsonArray(Mutant("1", "RuntimeError", 1, "Negate expression")) } };

        (await RunAsync("retest-args", Write("r.json", report), "--", "--project", "Anichron.API.csproj", "-m", "**/a.cs", "--concurrency", "1")).Should().Be(0);

        Output.Should().Be($"--project\nAnichron.API.csproj\n--concurrency\n1\n-m\n{source}{{4..8}}\n");
    }

    [Fact]
    public async Task ARetestedKill_IsSpliced_AndNamedBesideTheProjectsScore()
    {
        var report = Retested;

        (await RunAsync("retest", report, Write("retest.json", Project(Mutant("9", "Killed", 7, "Negate expression"))))).Should().Be(0, Log);

        const string table = "| Retested mutant | Mutator | Result | Reason |\n|---|---|---|---|\n| src/a.ts:7 | Negate expression | Killed | — |\n";
        Output.Should().Be(table);
        MarkdownSummary.Should().Be($"### Mutation score, Anichron.API: 100% (2 of 2 detected)\n\n{table}");
        Status(report, 0).Should().Be("Killed");
        Status(report, 1).Should().Be("Killed");
        (await File.ReadAllTextAsync(report, TestContext.Current.CancellationToken)).Should().StartWith("{\n  \"").And.EndWith("}\n");
    }

    [Fact]
    public async Task ARetestedTimeout_IsDetected()
    {
        (await RunAsync("retest", Retested, Write("retest.json", Project(Mutant("2", "Timeout", 7, "Negate expression"))))).Should().Be(0, Log);
    }

    [Theory]
    [InlineData("Survived")]
    [InlineData("NoCoverage")]
    public async Task ARetestedMutantNoTestDetects_FailsByName(string status)
    {
        var report = Retested;

        (await RunAsync("retest", report, Write("retest.json", Project(Mutant("2", status, 7, "Negate expression"))))).Should().Be(1);

        Log.Should().Be($"{report} has 1 retested mutant(s) no test detected:\n  src/a.ts:7 Negate expression: no reason given ({status})\n");
        MarkdownSummary.Should().StartWith("### Mutation score, Anichron.API: 50% (1 of 2 detected)\n").And.Contain($"| Negate expression | {status} |");
        Status(report, 1).Should().Be(status);
    }

    [Fact]
    public async Task MutantsThatErrorAgain_FailByName_AndTheRefusalStandsInTheScoresPlace()
    {
        var report = Write("reports/r.json", Project(Errored(), With(Errored(9), mutant => mutant["id"] = "3")));

        (await RunAsync("retest", report, Write("retest.json", Project(Errored(), Errored(9))))).Should().Be(1);

        Log.Should().Be(
            $"{report} has 2 retested mutant(s) no test detected:\n"
            + "  src/a.ts:7 Negate expression: The test host crashed | while testing this mutant. (RuntimeError)\n"
            + "  src/a.ts:9 Negate expression: The test host crashed | while testing this mutant. (RuntimeError)\n");
        MarkdownSummary.Should().StartWith($"{report} has 2 errored mutant(s)")
            .And.Contain("| src/a.ts:7 | Negate expression | RuntimeError | The test host crashed \\| while testing this mutant. |\n");
    }

    [Fact]
    public async Task ARetestOfAnUnfinishedRun_IsRefused()
    {
        var report = Write("reports/r.json", Project(Mutant("1", "Pending", 3, "Boolean mutation"), Errored()));

        (await RunAsync("retest", report, Write("retest.json", Project(Mutant("2", "Killed", 7, "Negate expression"))))).Should().Be(1);

        Log.Should().StartWith($"{report} has 1 pending mutant(s)");
        MarkdownSummary.Should().StartWith($"{report} has 1 pending mutant(s)");
    }

    [Fact]
    public async Task ARetestWithoutAReport_IsRefused_AndSaidInTheSummary()
    {
        var missing = Path.Combine(root.Path, "missing.json");
        var report = Retested;

        (await RunAsync("retest", report, missing)).Should().Be(1);

        MarkdownSummary.Should().StartWith($"report not found: {missing}\n{report} has 1 errored mutant(s)")
            .And.EndWith("  src/a.ts:7 Negate expression: The test host crashed | while testing this mutant.\n");
        Log.Should().Be(MarkdownSummary);
        Status(report, 1).Should().Be("RuntimeError");
    }

    // Badge

    [Theory]
    [InlineData(3, 4, "75%", "yellow")]
    [InlineData(1, 10, "10%", "red")]
    [InlineData(9, 10, "90%", "brightgreen")]
    [InlineData(4, 5, "80%", "brightgreen")]
    [InlineData(21, 50, "42%", "yellow")]
    [InlineData(41, 100, "41%", "red")]
    public async Task Badge_ColoursTheScoreByTheReportsBands(int detected, int total, string message, string colour)
    {
        var report = Write("r.json", StrykerReports.Of([.. "Killed".Times(detected), .. "Survived".Times(total - detected)]));

        (await RunAsync("badge", report)).Should().Be(0);

        JsonNode.DeepEquals(
                JsonNode.Parse(Output),
                new JsonObject { ["schemaVersion"] = 1, ["label"] = "mutation", ["message"] = message, ["color"] = colour })
            .Should().BeTrue(Output);
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ "null")]
    [InlineData(/*lang=json,strict*/ "{\"low\":42}")]
    [InlineData(/*lang=json,strict*/ "{\"high\":80}")]
    [InlineData(/*lang=json,strict*/ "{\"high\":\"80\",\"low\":42}")]
    [InlineData(/*lang=json,strict*/ "{\"high\":80,\"low\":\"42\"}")]
    [InlineData(/*lang=json,strict*/ "{\"high\":{},\"low\":42}")]
    [InlineData(/*lang=json,strict*/ "{\"high\":80,\"low\":[]}")]
    public async Task Badge_NeedsBothBands(string thresholds)
    {
        var report = StrykerReports.Of("Killed");
        report["thresholds"] = JsonNode.Parse(thresholds);
        var path = Write("r.json", report);

        (await RunAsync("badge", path)).Should().Be(1);

        Log.Should().Be($"{path} has no usable thresholds.high/.low — cannot choose a badge colour\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Badge_RefusesWhatTheTallyRefuses()
    {
        (await RunAsync("badge", Write("r.json", StrykerReports.Of("Killed", "Pending")))).Should().Be(1);

        Log.Should().Contain("did not finish");
    }

    // Compare

    private static readonly string[] EightOfTen = [.. "Killed".Times(8), .. "Survived".Times(2)];

    [Fact]
    public async Task IdenticalReports_Agree()
    {
        var report = Write("a.json", StrykerReports.Of(EightOfTen));

        (await RunAsync("compare", report, report)).Should().Be(0);

        Output.Should().Be("detected counts agree: 8\n");
        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task AMovedKillSplit_IsCaught_ThoughTheTotalIsUnchanged()
    {
        var a = Write("a.json", StrykerReports.Of(EightOfTen));
        var b = Write("b.json", StrykerReports.Of([.. "Killed".Times(5), .. "Survived".Times(5)]));

        (await RunAsync("compare", a, b)).Should().Be(1);

        Log.Should().Be($"detected counts diverge: 8 ({a}) vs 5 ({b})\nThe mutation measurement cannot be trusted; see docs/mutation-testing.md.\n");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task AMutantValidInOnlyOneRun_IsNamedAndLeftOut()
    {
        var a = Write("a.json", StrykerReports.Of(["Ignored", "Killed", .. EightOfTen[2..]]));
        var b = Write("b.json", StrykerReports.Of(["Timeout", "CompileError", .. EightOfTen[2..]]));

        (await RunAsync("compare", a, b)).Should().Be(0);

        Output.Should().Be(
            "left out, valid in only one run: Example.cs#1 (Ignored vs Timeout)\n"
            + "left out, valid in only one run: Example.cs#2 (Killed vs CompileError)\n"
            + "detected counts agree: 6\n");
    }

    [Fact]
    public async Task ADetectedMutantThatSurvivesInTheOtherRun_IsCaught()
    {
        var a = Write("a.json", StrykerReports.Of(EightOfTen));
        var b = Write("b.json", StrykerReports.Of(["Survived", .. EightOfTen[1..]]));

        (await RunAsync("compare", a, b)).Should().Be(1);

        Log.Should().StartWith("detected counts diverge: 8");
    }

    [Fact]
    public async Task MutantsListedInAnotherOrder_AreTheSameCode()
    {
        var reversed = StrykerReports.Of(EightOfTen);
        var mutants = reversed["files"]!["Example.cs"]!["mutants"]!.AsArray();
        var items = mutants.Select(mutant => mutant!.DeepClone()).Reverse().ToList();
        mutants.Clear();
        items.ForEach(mutants.Add);

        (await RunAsync("compare", Write("a.json", StrykerReports.Of(EightOfTen)), Write("b.json", reversed))).Should().Be(0);

        Output.Should().Be("detected counts agree: 8\n");
    }

    [Fact]
    public async Task Compare_RefusesReportsOfDifferentCode()
    {
        var other = StrykerReports.Of(EightOfTen);
        other["files"] = new JsonObject { ["Other.cs"] = StrykerReports.File(EightOfTen) };

        (await RunAsync("compare", Write("a.json", StrykerReports.Of(EightOfTen)), Write("b.json", other))).Should().Be(1);

        Log.Should().Be("the reports mutate different code; compare needs two runs of one commit\n");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Compare_RefusesWhatEitherTallyRefuses(bool second)
    {
        var good = Write("good.json", StrykerReports.Of(EightOfTen));
        var bad = Write("bad.json", StrykerReports.Of("Ignored"));

        (await RunAsync(second ? ["compare", good, bad] : ["compare", bad, good])).Should().Be(1);

        Log.Should().Be($"no detectable mutants in {bad} — refusing to report a number\n");
    }

    // Merge

    [Fact]
    public async Task Merge_KeepsEverySourceFile_AndPrefixesMutantIdsWithTheReportsPosition()
    {
        var merged = await MergedAsync(Core, Worker);

        merged["files"]!.AsObject().Select(file => file.Key).Should().Equal("/repo/src/Core/Queue.cs", "/repo/src/Worker/Executor.cs");
        Ids(merged).Should().Equal("1.7:Killed", "1.8:Survived", "2.7:Timeout");
        merged["files"]!["/repo/src/Core/Queue.cs"]!["mutants"]![0]!["killedBy"]!.ToJsonString().Should().Be("[\"t-queue\"]");
    }

    [Fact]
    public async Task Merge_JoinsATestFilesTestsOncePerId_AndKeepsTheRest()
    {
        var merged = await MergedAsync(Core, Worker);

        merged["testFiles"]!.ToJsonString().Should().Be(
            /*lang=json,strict*/ """{"/repo/src/Core.Tests.Unit/QueueTests.cs":{"language":"cs","tests":[{"id":"t-queue","name":"Enqueue"}]},"/repo/src/Worker.Tests.Unit/SharedTests.cs":{"language":"cs","tests":[{"id":"t-exec","name":"Executes"},{"id":"t-shared","name":"Uses"}]}}""");
    }

    [Fact]
    public async Task Merge_KeepsTheSchemaVersionAndThresholds_AndTheDeepestCommonRoot()
    {
        var merged = await MergedAsync(Core, Worker);

        merged["schemaVersion"]!.ToJsonString().Should().Be("\"2\"");
        merged["thresholds"]!.ToJsonString().Should().Be(/*lang=json,strict*/ """{"high":100,"low":100}""");
        merged["projectRoot"]!.ToString().Should().Be("/repo/src");
        Output.Should().StartWith("{\n  \"schemaVersion\"");
    }

    [Fact]
    public async Task ARootThatOnlySharesANamePrefix_IsNoCommonFolder()
    {
        var merged = await MergedAsync(
            With(Core, report => report["projectRoot"] = "/repo/src/App"),
            With(Worker, report => report["projectRoot"] = "/repo/src/Application"));

        merged["projectRoot"]!.ToString().Should().Be("/repo/src");
    }

    [Fact]
    public async Task ReportsWithoutRoots_HaveAnEmptyOne()
    {
        var merged = await MergedAsync(With(Core, report => report.Remove("projectRoot")), With(Worker, report => report.Remove("projectRoot")));

        merged["projectRoot"]!.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ASingleReport_KeepsItsRoot_AndMergesToItselfWithIdsPrefixed()
    {
        var merged = await MergedAsync(Core);

        merged["projectRoot"]!.ToString().Should().Be("/repo/src/Core");
        Ids(merged).Should().Equal("1.7:Killed", "1.8:Survived");
    }

    [Fact]
    public async Task TheMergedReport_TalliesAsTheSum()
    {
        var merged = Write("merged.json", await MergedAsync(Core, Worker));
        output.GetStringBuilder().Clear();

        (await RunAsync("tally", merged)).Should().Be(0);

        Output.Should().StartWith("{\"detected\":2,\"total\":3,");
    }

    [Fact]
    public async Task FilesAndTestFiles_AreSortedByPath()
    {
        var b = With(StrykerReports.Of("Killed"), report =>
        {
            report["files"] = new JsonObject { ["b.cs"] = StrykerReports.File("Killed") };
            report["testFiles"] = new JsonObject { ["b.test.cs"] = new JsonObject { ["tests"] = new JsonArray(new JsonObject { ["id"] = "2", ["name"] = "two" }) } };
        });
        var a = With(StrykerReports.Of("Killed"), report =>
        {
            report["files"] = new JsonObject { ["a.cs"] = StrykerReports.File("Killed") };
            report["testFiles"] = new JsonObject { ["a.test.cs"] = new JsonObject() };
        });

        var merged = await MergedAsync(b, a);

        merged["files"]!.AsObject().Select(file => file.Key).Should().Equal("a.cs", "b.cs");
        merged["testFiles"]!.ToJsonString().Should().Be(/*lang=json,strict*/ """{"a.test.cs":{"tests":[]},"b.test.cs":{"tests":[{"id":"2","name":"two"}]}}""");
    }

    [Fact]
    public async Task ReportsWithoutTestFiles_MergeToNone()
    {
        var merged = await MergedAsync(With(Core, report => report.Remove("testFiles")));

        merged["testFiles"]!.ToJsonString().Should().Be("{}");
    }

    [Fact]
    public async Task AFileTestedInTwoReports_IsRefused()
    {
        (await RunAsync("merge", Write("a.json", Core), Write("b.json", Core))).Should().Be(1);

        Log.Should().Be("merge refused: /repo/src/Core/Queue.cs is tested in more than one report\n");
    }

    [Fact]
    public async Task EveryFileTestedTwice_IsNamed()
    {
        var both = With(Core, report => report["files"]!["/repo/src/Core/Alpha.cs"] = StrykerReports.File("Killed"));

        (await RunAsync("merge", Write("a.json", both), Write("b.json", both.DeepClone()))).Should().Be(1);

        Log.Should().Be("merge refused: /repo/src/Core/Alpha.cs, /repo/src/Core/Queue.cs is tested in more than one report\n");
    }

    [Fact]
    public async Task AFileInTwoReports_ComesFromTheOneThatTestedIt()
    {
        var ignored = With(Core, report => report["files"]!["/repo/src/Core/Queue.cs"] = StrykerReports.File("Ignored", "CompileError"));

        Ids(await MergedAsync(ignored, Core)).Should().Equal("2.7:Killed", "2.8:Survived");
    }

    [Fact]
    public async Task AFileWithOneTestedMutant_WasTested()
    {
        var ignored = With(Core, report => report["files"]!["/repo/src/Core/Queue.cs"] = StrykerReports.File("Ignored", "Ignored"));
        var mixed = With(Core, report => report["files"]!["/repo/src/Core/Queue.cs"] = StrykerReports.File("Ignored", "Killed"));

        Ids(await MergedAsync(ignored, mixed)).Should().Equal("2.1:Ignored", "2.2:Killed");
    }

    [Fact]
    public async Task AFileNoReportTested_ComesFromTheFirst()
    {
        var ignored = With(Core, report => report["files"]!["/repo/src/Core/Queue.cs"] = StrykerReports.File("Ignored", "CompileError"));

        Ids(await MergedAsync(ignored, ignored.DeepClone().AsObject())).Should().Equal("1.1:Ignored", "1.2:CompileError");
    }

    [Fact]
    public async Task ATestIdWithTwoNames_IsRefused()
    {
        var renamed = With(Core, report =>
        {
            report["files"] = new JsonObject();
            report["testFiles"]!["/repo/src/Worker.Tests.Unit/SharedTests.cs"]!["tests"]![0]!["name"] = "Other";
            report["testFiles"]!["/repo/src/Core.Tests.Unit/QueueTests.cs"]!["tests"]!.AsArray().Add(new JsonObject { ["id"] = "t-exec" });
        });

        (await RunAsync("merge", Write("a.json", renamed), Write("b.json", Worker))).Should().Be(1);

        Log.Should().Be("merge refused: test id t-exec, t-shared has more than one name\n");
    }

    [Fact]
    public async Task DifferingSchemaVersions_AreRefused()
    {
        var newer = With(Core, report =>
        {
            report["files"] = new JsonObject();
            report["schemaVersion"] = "3";
        });

        (await RunAsync("merge", Write("a.json", newer), Write("b.json", Worker))).Should().Be(1);

        Log.Should().Be("merge refused: schema versions differ: 2, 3\n");
    }

    [Theory]
    [InlineData("3", "3")]
    [InlineData(null, "")]
    public async Task AnUnknownSchemaVersion_IsRefused_EvenWhenAllAgree(string? version, string said)
    {
        var report = With(Core, report => report["schemaVersion"] = version);

        (await RunAsync("merge", Write("a.json", report))).Should().Be(1);

        Log.Should().Be($"merge refused: unknown schema version {said}; merge knows version 2\n");
    }

    [Fact]
    public async Task DifferingThresholds_AreRefused()
    {
        var lower = With(Core, report =>
        {
            report["files"] = new JsonObject();
            report["thresholds"]!["low"] = 80;
        });

        (await RunAsync("merge", Write("a.json", Worker), Write("b.json", lower))).Should().Be(1);

        Log.Should().Be("merge refused: thresholds differ between the reports\n");
    }

    [Fact]
    public async Task Merge_NamesAMissingReport_BeforeReadingAny()
    {
        var missing = Path.Combine(root.Path, "missing.json");

        (await RunAsync("merge", Write("a.json", "not json"), missing)).Should().Be(1);

        Log.Should().Be($"report not found: {missing}\n");
    }

    // Merge parts

    private const string Plan = /*lang=json,strict*/ """[{"name":"Anichron.Core","project":"Anichron.Core.csproj"},{"name":"Anichron.Worker","project":"Anichron.Worker.csproj"}]""";

    private string Parts => Path.Combine(root.Path, "parts");

    private string Into => Path.Combine(root.Path, "out");

    private void Part(string name, JsonNode report) => Write(Path.Combine("parts", $"mutation-part-{name}", "mutation-report.json"), report);

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData(/*lang=json,strict*/ "{\"name\":\"Anichron.Core\"}")]
    public async Task APlanListingNoProject_Fails(string projects)
    {
        (await RunAsync("merge-parts", projects, Parts, Into)).Should().Be(1);

        Log.Should().Be("no mutation target list to merge against\n");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ "[{\"project\":\"Anichron.Core.csproj\"}]", /*lang=json,strict*/ "{\"project\":\"Anichron.Core.csproj\"}")]
    [InlineData(/*lang=json,strict*/ "[null]", "")]
    public async Task ARunWithoutAName_Fails(string projects, string said)
    {
        (await RunAsync("merge-parts", projects, Parts, Into)).Should().Be(1);

        Log.Should().Be($"a planned run without a name: {said}\n");
    }

    [Fact]
    public async Task ARunWithoutAProject_Fails()
    {
        (await RunAsync("merge-parts", /*lang=json,strict*/ """[{"name":"Anichron.Core"}]""", Parts, Into)).Should().Be(1);

        Log.Should().Be("a planned run without a project: {\"name\":\"Anichron.Core\"}\n");
    }

    [Fact]
    public async Task EveryProjectWithoutAReport_IsNamed_AndNothingIsWritten()
    {
        Part("Anichron.Core", Core);

        (await RunAsync("merge-parts", /*lang=json,strict*/ """[{"name":"Anichron.Api","project":"Anichron.Api.csproj"},{"name":"Anichron.Core","project":"Anichron.Core.csproj"},{"name":"Anichron.Worker","project":"Anichron.Worker.csproj"}]""", Parts, Into)).Should().Be(1);

        Log.Should().Be("no mutation report from: Anichron.Api Anichron.Worker\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task EveryReportPresent_MergesBesideTheViewer()
    {
        Part("Anichron.Core", Core);
        Part("Anichron.Worker", Worker);
        var merged = await MergedAsync(Core, Worker);
        output.GetStringBuilder().Clear();

        (await RunAsync("merge-parts", Plan, Parts, Into)).Should().Be(0);

        (await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.json"), TestContext.Current.CancellationToken))
            .Should().Be($"{merged.ToJsonString(new() { WriteIndented = true })}\n");
        (await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.html"), TestContext.Current.CancellationToken)).Should().Be(Viewer);
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEarlierMerge_IsReplaced()
    {
        Part("Anichron.Core", Core);
        Part("Anichron.Worker", Worker);
        Write(Path.Combine("out", "mutation-report.html"), "old");

        (await RunAsync("merge-parts", Plan, Parts, Into)).Should().Be(0);

        (await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.html"), TestContext.Current.CancellationToken)).Should().Be(Viewer);
    }

    [Fact]
    public async Task ARefusedMerge_LeavesNothingBehind()
    {
        Part("Anichron.Core", Core);
        Part("Anichron.Worker", Core);

        (await RunAsync("merge-parts", Plan, Parts, Into)).Should().Be(1);

        Log.Should().StartWith("merge refused: ");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task OutsideACheckout_NothingIsWritten()
    {
        Part("Anichron.Core", Core);
        Part("Anichron.Worker", Worker);
        checkout = () => throw new GitException("git rev-parse failed: fatal: not a git repository");

        (await RunAsync("merge-parts", Plan, Parts, Into)).Should().Be(1);

        Log.Should().Be("git rev-parse failed: fatal: not a git repository\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task AOneProjectPlan_ReadsItsReportFromThePartsFolderItself()
    {
        Write(Path.Combine("parts", "mutation-report.json"), Core);
        var merged = await MergedAsync(Core);

        (await RunAsync("merge-parts", /*lang=json,strict*/ """[{"name":"Anichron.Core (changed tests)","project":"Anichron.Core.csproj"}]""", Parts, Into)).Should().Be(0);

        (await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.json"), TestContext.Current.CancellationToken))
            .Should().Be($"{merged.ToJsonString(new() { WriteIndented = true })}\n");
    }

    [Fact]
    public async Task AOneProjectPlan_WithNoReportThere_NamesTheProject()
    {
        Part("Anichron.Core", Core);

        (await RunAsync("merge-parts", /*lang=json,strict*/ """[{"name":"Anichron.Core","project":"Anichron.Core.csproj"}]""", Parts, Into)).Should().Be(1);

        Log.Should().Be("no mutation report from: Anichron.Core\n");
    }

    [Fact]
    public async Task TheOnlyReportOfSeveral_IsSaidToHaveArrivedWithoutItsName()
    {
        Write(Path.Combine("parts", "mutation-report.json"), Core);

        (await RunAsync("merge-parts", Plan, Parts, Into)).Should().Be(1);

        Log.Should().Be("one mutation report arrived, without its name, of: Anichron.Core Anichron.Worker\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    // Shards

    private const string SplitPlan = /*lang=json,strict*/ """
        [
          { "name": "Anichron.Worker", "project": "Anichron.Worker.csproj" },
          { "name": "Core (1 of 3)", "project": "Core.csproj" },
          { "name": "Core (2 of 3)", "project": "Core.csproj", "mutates": ["Core/Clock.cs", "Core/Work/Queue.cs"] },
          { "name": "Core (3 of 3)", "project": "Core.csproj", "mutates": ["Core/Work/Lease.cs"] }
        ]
        """;

    private static JsonObject LeftOutInAFolder => new() { ["language"] = "none", ["source"] = "File ignored by mutate filter", ["mutants"] = new JsonArray() };

    private static JsonObject LeftOutInTheProjectsFolder => new()
    {
        ["language"] = "cs",
        ["source"] = "class Clock;",
        ["mutants"] = new JsonArray(
            Mutant("1", "Ignored", 1, "Boolean mutation", "Suppressed by a comment"), Mutant("2", "Ignored", 2, "Boolean mutation", "Removed by mutate filter")),
    };

    private static JsonObject CoreFiles(JsonObject? clock, JsonObject? queue, JsonObject? lease, JsonObject? rest)
    {
        var report = Core;
        report["testFiles"] = new JsonObject();
        report["files"] = new JsonObject(new (string Path, JsonObject? File)[] { ("Clock.cs", clock), ("Work/Queue.cs", queue), ("Work/Lease.cs", lease), ("Work/Rest.cs", rest) }
            .Where(file => file.File is not null)
            .Select(file => KeyValuePair.Create($"/repo/src/Core/{file.Path}", (JsonNode?)file.File)));
        return report;
    }

    private Task<int> MergeShardsAsync(JsonObject first, JsonObject second, string plan = SplitPlan)
    {
        Part("Anichron.Worker", Worker);
        Part("Core (1 of 3)", first);
        Part("Core (2 of 3)", second);
        Part("Core (3 of 3)", CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, StrykerReports.File("Timeout"), LeftOutInAFolder));
        return RunAsync("merge-parts", plan, Parts, Into);
    }

    private static JsonObject FirstShard => CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, LeftOutInAFolder, StrykerReports.File("Survived"));

    private static JsonObject SecondShard => CoreFiles(StrykerReports.File("Killed"), StrykerReports.File("Killed", "NoCoverage"), LeftOutInAFolder, LeftOutInAFolder);

    [Fact]
    public async Task ASplitRunsShards_MergeIntoTheReportOfEveryFile()
    {
        (await MergeShardsAsync(FirstShard, SecondShard)).Should().Be(0, Log);

        var merged = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.json"), TestContext.Current.CancellationToken))!;
        merged["files"]!.AsObject().Select(file => (file.Key, string.Join(' ', file.Value!["mutants"]!.AsArray().Select(mutant => mutant!["status"])))).Should().Equal(
            ("/repo/src/Core/Clock.cs", "Killed"),
            ("/repo/src/Core/Work/Lease.cs", "Timeout"),
            ("/repo/src/Core/Work/Queue.cs", "Killed NoCoverage"),
            ("/repo/src/Core/Work/Rest.cs", "Survived"),
            ("/repo/src/Worker/Executor.cs", "Timeout"));
    }

    [Fact]
    public async Task AFileWithNothingToTest_ComesFromTheShardThatDidNotLeaveItOut()
    {
        var queue = StrykerReports.File("Ignored", "CompileError");
        queue["source"] = "class Queue;";

        (await MergeShardsAsync(FirstShard, CoreFiles(StrykerReports.File("Killed"), queue, LeftOutInAFolder, LeftOutInAFolder))).Should().Be(0, Log);

        var merged = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Into, "mutation-report.json"), TestContext.Current.CancellationToken))!;
        var file = merged["files"]!["/repo/src/Core/Work/Queue.cs"]!;
        file["source"]!.ToString().Should().Be("class Queue;");
        file["mutants"]!.AsArray().Select(mutant => mutant!["status"]!.ToString()).Should().Equal("Ignored", "CompileError");
    }

    [Fact]
    public async Task AShardWithoutAReport_IsNamed()
    {
        Part("Anichron.Worker", Worker);
        Part("Core (1 of 3)", FirstShard);
        Part("Core (3 of 3)", SecondShard);

        (await RunAsync("merge-parts", SplitPlan, Parts, Into)).Should().Be(1);

        Log.Should().Be("no mutation report from: Core (2 of 3)\n");
    }

    [Fact]
    public async Task AFileItsOwnShardLeftOut_RefusesTheMerge()
    {
        (await MergeShardsAsync(FirstShard, CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, LeftOutInAFolder, LeftOutInAFolder))).Should().Be(1);

        Log.Should().Be("merge refused: Core (2 of 3) left out files it was asked to mutate: Core/Clock.cs, Core/Work/Queue.cs\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task AFileItsOwnShardDoesNotList_RefusesTheMerge()
    {
        (await MergeShardsAsync(FirstShard, CoreFiles(StrykerReports.File("Killed"), null, LeftOutInAFolder, LeftOutInAFolder))).Should().Be(1);

        Log.Should().Be("merge refused: Core (2 of 3) left out files it was asked to mutate: Core/Work/Queue.cs\n");
    }

    private static JsonObject Reworded(JsonObject file)
        => JsonNode.Parse(file.ToJsonString()
            .Replace("File ignored by mutate filter", "Skipped", StringComparison.Ordinal)
            .Replace("Removed by mutate filter", "Skipped", StringComparison.Ordinal))!.AsObject();

    [Fact]
    public async Task ATestedFileTheFirstShardDoesNotMarkAsLeftOut_RefusesTheMerge_SoThatARewordedMarkIsNoticed()
    {
        var reworded = CoreFiles(Reworded(LeftOutInTheProjectsFolder), Reworded(LeftOutInAFolder), LeftOutInAFolder, StrykerReports.File("Survived"));

        (await MergeShardsAsync(reworded, SecondShard)).Should().Be(1);

        Log.Should().Be("merge refused: Core (1 of 3) does not mark as left out what Core (2 of 3) tested: Core/Clock.cs, Core/Work/Queue.cs\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task ATestedFileTheFirstShardDoesNotList_RefusesTheMerge()
    {
        (await MergeShardsAsync(CoreFiles(LeftOutInTheProjectsFolder, null, LeftOutInAFolder, StrykerReports.File("Survived")), SecondShard)).Should().Be(1);

        Log.Should().Be("merge refused: Core (1 of 3) does not mark as left out what Core (2 of 3) tested: Core/Work/Queue.cs\n");
    }

    [Fact]
    public async Task ALaterShardsFiles_AreHeldAgainstTheFirstShardToo()
    {
        (await MergeShardsAsync(CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, StrykerReports.File("Killed"), StrykerReports.File("Survived")), SecondShard)).Should().Be(1);

        Log.Should().Be("merge refused: Core (1 of 3) does not mark as left out what Core (3 of 3) tested: Core/Work/Lease.cs\n");
    }

    [Theory]
    [InlineData]
    [InlineData("Ignored", "CompileError")]
    public async Task AFileWithNothingToTest_NeedsNoMark(params string[] statuses)
    {
        var first = CoreFiles(StrykerReports.File(statuses), LeftOutInAFolder, LeftOutInAFolder, StrykerReports.File("Survived"));

        (await MergeShardsAsync(first, CoreFiles(StrykerReports.File(statuses), StrykerReports.File("Killed"), LeftOutInAFolder, LeftOutInAFolder))).Should().Be(0, Log);
    }

    // The shards' evenness

    private static JsonObject Tested(string status, int coveringTests)
        => new() { ["id"] = "1", ["status"] = status, ["coveredBy"] = new JsonArray([.. Enumerable.Range(0, coveringTests).Select(test => JsonValue.Create($"t{test}"))]) };

    private static JsonObject Shard(params (string File, JsonObject[] Mutants)[] files)
        => new() { ["files"] = new JsonObject(files.Select(file => KeyValuePair.Create(file.File, (JsonNode?)new JsonObject { ["mutants"] = new JsonArray([.. file.Mutants]) }))) };

    private static string Named(params string[] names) => new JsonArray([.. names.Select(name => new JsonObject { ["name"] = name, ["project"] = "Any.csproj" })]).ToJsonString();

    private string JobSummary => Path.Combine(root.Path, "summary.md");

    private Task<int> ShardsAsync(params string[] names) => RunAsync("shards", Named(names), Parts, JobSummary);

    [Fact]
    public async Task ASplitRun_ListsItsShardsInTheSummary_AndWarnsOfAnUnevenOne()
    {
        await File.WriteAllTextAsync(JobSummary, "before\n", TestContext.Current.CancellationToken);
        Part("Anichron.Worker", Shard(("/src/W.cs", [Tested("Killed", 900)])));
        Part("Core (1 of 2)", Shard(("/src/A.cs", [Tested("Killed", 1), Tested("Timeout", 2), Tested("Ignored", 50), Tested("CompileError", 50)])));
        Part("Core (2 of 2)", Shard(
            ("/src/B.cs", [Tested("Killed", 3), new JsonObject { ["id"] = "2", ["status"] = "NoCoverage" }, new JsonObject { ["id"] = "3", ["status"] = "NoCoverage" }]),
            ("/src/C.cs", [Tested("Timeout", 2), Tested("Timeout", 2)])));

        (await ShardsAsync("Anichron.Worker", "Core (1 of 2)", "Core (2 of 2)")).Should().Be(0, Log);

        (await File.ReadAllTextAsync(JobSummary, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n").Should().Be(
            """
            before
            ### Mutation shards of Core

            | Shard | Mutants | Covering tests | Timeouts |
            |---|---|---|---|
            | Core (1 of 2) | 2 | 3 | 1 |
            | Core (2 of 2) | 5 | 7 | 2 |

            The largest shard has 1.40 times the average shard's covering tests.


            """);
        Output.Should().Be("::warning::the shards of Core are uneven: Core (2 of 2) has 1.40 times the average shard's covering tests, most of them in /src/C.cs\n");
    }

    [Theory]
    [InlineData(13, 7, "1.30")]
    [InlineData(5, 5, "1.00")]
    [InlineData(0, 0, "1.00")]
    public async Task ShardsUpToTheLimit_AreListedWithoutAWarning(int first, int second, string ratio)
    {
        Part("Core (1 of 2)", Shard(("/src/A.cs", [Tested("Killed", first)])));
        Part("Core (2 of 2)", Shard(("/src/B.cs", [Tested("Killed", second)])));

        (await ShardsAsync("Core (1 of 2)", "Core (2 of 2)")).Should().Be(0, Log);

        (await File.ReadAllTextAsync(JobSummary, TestContext.Current.CancellationToken)).Should().Contain($"has {ratio} times");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task EachSplitRun_IsMeasuredByItself()
    {
        Part("Core (1 of 2)", Shard(("/src/A.cs", [Tested("Killed", 5)])));
        Part("Core (2 of 2)", Shard(("/src/B.cs", [Tested("Killed", 5)])));
        Part("Worker (1 of 2)", Shard());
        Part("Worker (2 of 2)", Shard(("/src/D.cs", [Tested("Killed", 4)])));

        (await ShardsAsync("Core (1 of 2)", "Core (2 of 2)", "Worker (1 of 2)", "Worker (2 of 2)")).Should().Be(0, Log);

        (await File.ReadAllLinesAsync(JobSummary, TestContext.Current.CancellationToken)).Where(line => line.StartsWith("###", StringComparison.Ordinal))
            .Should().Equal("### Mutation shards of Core", "### Mutation shards of Worker");
        Output.Should().Be("::warning::the shards of Worker are uneven: Worker (2 of 2) has 2.00 times the average shard's covering tests, most of them in /src/D.cs\n");
    }

    [Fact]
    public async Task ARunThatIsNotSplit_SaysNothingOfShards()
    {
        Part("Core", Shard(("/src/A.cs", [Tested("Killed", 5)])));
        Part("Core (changed tests)", Shard(("/src/B.cs", [Tested("Killed", 1)])));

        (await ShardsAsync("Core", "Core (changed tests)")).Should().Be(0, Log);

        (await File.ReadAllTextAsync(JobSummary, TestContext.Current.CancellationToken)).Should().BeEmpty();
        Output.Should().BeEmpty();
    }

    // Scoped runs

    private const string ScopedSplitPlan = /*lang=json,strict*/ """
        [
          { "name": "Anichron.Worker", "project": "Anichron.Worker.csproj" },
          { "name": "Core (1 of 3)", "project": "Core.csproj", "mutates": ["Core/Work/Rest.cs"] },
          { "name": "Core (2 of 3)", "project": "Core.csproj", "mutates": ["Core/Clock.cs", "Core/Work/Queue.cs"] },
          { "name": "Core (3 of 3)", "project": "Core.csproj", "mutates": ["Core/Work/Lease.cs"] }
        ]
        """;

    private static string ScopedPlan(params string[] files)
        => $$"""[{"name":"Anichron.Worker","project":"Anichron.Worker.csproj"},{"name":"Core","project":"Core.csproj","mutates":[{{string.Join(',', files.Select(file => $"\"{file}\""))}}]}]""";

    private Task<int> MergeScopedAsync(JsonObject core, params string[] files)
    {
        Part("Anichron.Worker", Worker);
        Part("Core", core);
        return RunAsync("merge-parts", ScopedPlan(files), Parts, Into);
    }

    [Fact]
    public async Task AFileAScopedRunLeftOut_RefusesTheMerge_ByEitherMark_ThoughAnotherRunHasMutants()
    {
        var core = CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, StrykerReports.File("Killed"), null);

        (await MergeScopedAsync(core, "Core/Clock.cs", "Core/Work/Lease.cs", "Core/Work/Queue.cs")).Should().Be(1);

        Log.Should().Be("merge refused: Core left out files it was asked to mutate: Core/Clock.cs, Core/Work/Queue.cs\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task AFileTheOnlyRunLeftOut_RefusesTheMerge()
    {
        Write(Path.Combine("parts", "mutation-report.json"), CoreFiles(null, LeftOutInAFolder, null, null));

        (await RunAsync("merge-parts", /*lang=json,strict*/ """[{"name":"Core","project":"Core.csproj","mutates":["Core/Work/Queue.cs"]}]""", Parts, Into)).Should().Be(1);

        Log.Should().Be("merge refused: Core left out files it was asked to mutate: Core/Work/Queue.cs\n");
        Directory.Exists(Into).Should().BeFalse();
    }

    [Fact]
    public async Task AFileAScopedRunDoesNotList_RefusesTheMerge()
    {
        (await MergeScopedAsync(CoreFiles(StrykerReports.File("Killed"), null, null, null), "Core/Clock.cs", "Core/Work/Queue.cs")).Should().Be(1);

        Log.Should().Be("merge refused: Core left out files it was asked to mutate: Core/Work/Queue.cs\n");
    }

    [Fact]
    public async Task AFileAScopedRunsFirstShardLeftOut_RefusesTheMerge()
    {
        (await MergeShardsAsync(CoreFiles(LeftOutInTheProjectsFolder, LeftOutInAFolder, LeftOutInAFolder, LeftOutInAFolder), SecondShard, ScopedSplitPlan)).Should().Be(1);

        Log.Should().Be("merge refused: Core (1 of 3) left out files it was asked to mutate: Core/Work/Rest.cs\n");
    }

    [Fact]
    public async Task AScopedRunsShards_AreHeldAgainstTheFirstOne()
    {
        (await MergeShardsAsync(FirstShard, SecondShard, ScopedSplitPlan)).Should().Be(0, Log);
        var reworded = CoreFiles(Reworded(LeftOutInTheProjectsFolder), LeftOutInAFolder, LeftOutInAFolder, StrykerReports.File("Survived"));

        (await MergeShardsAsync(reworded, SecondShard, ScopedSplitPlan)).Should().Be(1);

        Log.Should().Be("merge refused: Core (1 of 3) does not mark as left out what Core (2 of 3) tested: Core/Clock.cs\n");
    }

    [Fact]
    public async Task AScopedRunOfExcludedFilesOnly_HasNothingToRefuse()
    {
        (await MergeScopedAsync(CoreFiles(LeftOutInTheProjectsFolder, null, null, null))).Should().Be(0, Log);
    }

    [Fact]
    public async Task AFileWithoutMutants_WasNotLeftOut()
    {
        (await MergeScopedAsync(CoreFiles(StrykerReports.File(), null, null, null), "Core/Clock.cs")).Should().Be(0, Log);
    }

    [Fact]
    public async Task AChangedTestsRun_IsNotHeldAgainstItsProjectsScopedRun()
    {
        Part("Core", CoreFiles(StrykerReports.File("Killed"), LeftOutInAFolder, null, null));
        Part("Core (changed tests)", CoreFiles(LeftOutInTheProjectsFolder, StrykerReports.File("Killed"), null, null));

        (await RunAsync(
            "merge-parts",
            /*lang=json,strict*/ """[{"name":"Core","project":"Core.csproj","mutates":["Core/Clock.cs"]},{"name":"Core (changed tests)","project":"Core.csproj"}]""",
            Parts,
            Into)).Should().Be(0, Log);
    }

    // Artifacts

    [Fact]
    public async Task Artifacts_NameThePattern()
    {
        (await RunAsync("artifacts")).Should().Be(0);

        Output.Should().Be("parts=mutation-part-*\n");
    }
}
