using Anichron.Tools.Stryker;
using Anichron.Tools.Tests.Unit.Mutation;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Stryker;

public sealed class ReportRetestTests : IDisposable
{
    private const string Negated = "retryALostRotation && rotating == stored";
    private readonly ScratchDirectory root = new();
    private readonly string source;

    public ReportRetestTests()
    {
        source = Path.Combine(root.Path, "TokenService.cs");
        File.WriteAllText(source, $"{string.Concat(Enumerable.Repeat("// A line é\n", 67))}        if ({Negated})\n            return;\n");
    }

    public void Dispose() => root.Dispose();

    private static JsonObject Location(int line, int start, int endLine, int end)
        => new()
        {
            ["start"] = new JsonObject { ["line"] = line, ["column"] = start },
            ["end"] = new JsonObject { ["line"] = endLine, ["column"] = end },
        };

    private static JsonObject Mutant(string id, string status, string replacement = $"!({Negated})", string mutator = "Negate expression")
        => new()
        {
            ["id"] = id,
            ["mutatorName"] = mutator,
            ["replacement"] = replacement,
            ["location"] = Location(68, 13, 68, 53),
            ["status"] = status,
            ["statusReason"] = "The test host crashed or became unreachable while testing this mutant",
        };

    private static JsonObject At(JsonObject mutant, JsonObject location)
    {
        mutant["location"] = location;
        return mutant;
    }

    private StrykerReport Report(params JsonObject[] mutants) => ReportOf(source, mutants);

    private static StrykerReport ReportOf(string file, params JsonObject[] mutants)
        => new("report.json", new JsonObject { ["files"] = new JsonObject { [file] = new JsonObject { ["mutants"] = new JsonArray(mutants) } } });

    private static StrykerReport WithTest(StrykerReport report, string name)
    {
        report.Json["testFiles"] = new JsonObject { ["Tests.cs"] = new JsonObject { ["tests"] = new JsonArray(new JsonObject { ["id"] = "t1", ["name"] = name }) } };
        return report;
    }

    private static string[] Mutants(StrykerReport report)
        => [.. report.Files.SelectMany(file => StrykerReport.Mutants(file.Value)).Select(mutant => $"{mutant["id"]}:{mutant["status"]}")];

    private string[] Spanned(IEnumerable<string> arguments)
    {
        var text = File.ReadAllText(source);
        return [.. arguments.Where(argument => argument.StartsWith($"{source}{{", StringComparison.Ordinal)).Select(argument =>
        {
            var bounds = argument[(source.Length + 1)..^1].Split("..").Select(bound => int.Parse(bound, CultureInfo.InvariantCulture)).ToArray();
            return text[bounds[0]..bounds[1]];
        })];
    }

    // Arguments

    [Fact]
    public void ARetest_CoversExactlyTheErroredNode()
        => Spanned(ReportRetest.Arguments(Report(Mutant("1", "Killed"), Mutant("2", "RuntimeError")), [])).Should().Equal(Negated);

    [Fact]
    public void ANodeOverSeveralLines_IsCoveredToItsEnd()
        => Spanned(ReportRetest.Arguments(Report(At(Mutant("1", "RuntimeError"), Location(68, 9, 69, 20))), []))
            .Should().Equal($"if ({Negated})\n            return;");

    [Fact]
    public void EachErroredSpan_IsNamedOnce()
    {
        var arguments = ReportRetest.Arguments(
            Report(Mutant("1", "RuntimeError"), Mutant("2", "RuntimeError", "false"), At(Mutant("3", "RuntimeError"), Location(68, 13, 68, 31))), []);

        arguments.Should().HaveCount(4);
        arguments.Where((_, index) => index % 2 == 0).Should().AllBe("-m");
        Spanned(arguments).Should().Equal(Negated, "retryALostRotation");
    }

    [Fact]
    public void AScopedRunsNarrowing_IsDropped_AndEveryOtherArgumentKept()
    {
        string[] scoped =
        [
            "--project", "Anichron.API.csproj", "-m", "**/Anichron.API/Security/TokenService.cs", "-m", "!**/Migrations/**", "--mutate", "**/Other.cs",
            "--concurrency", "1", "--output", "../../mutation", "--config-file", "../stryker-config.json",
        ];

        ReportRetest.Arguments(Report(Mutant("1", "RuntimeError")), scoped).SkipLast(2)
            .Should().Equal("--project", "Anichron.API.csproj", "--concurrency", "1", "--config-file", "../stryker-config.json");
    }

    [Fact]
    public async Task EveryRunOfThePlan_RetestsWithItsProjectAlone()
    {
        await using var workspace = await MutationWorkspace.CreateAsync();
        await workspace.ChangeAsync("src/App/Foo.cs", "class Foo { int x; }");
        await workspace.ChangeAsync("src/App.Tests.Unit/OrphanTests.cs", "class OrphanTests { }");
        var plan = JsonNode.Parse((await workspace.PlanAsync()).Output)!["projects"]!.AsArray();
        string[][] runs = [.. plan.Select(run => run!["args"]!.AsArray().Select(argument => argument!.ToString()).ToArray())];

        runs.Should().HaveCount(2);
        runs[0].Should().Contain("**/App/Foo.cs");
        runs[1].Should().Contain($"--since:{FakeMutationGit.MergeBase}");
        runs.Select(run => ReportRetest.Arguments(Report(Mutant("1", "RuntimeError")), run).SkipLast(2))
            .Should().AllSatisfy(arguments => arguments.Should().Equal("--project", "App.csproj"));
    }

    [Theory]
    [InlineData("--since")]
    [InlineData("--since:0123abc")]
    public void AChangedTestsRunsSince_IsDropped_WithoutTheArgumentAfterIt(string since)
        => ReportRetest.Arguments(Report(Mutant("1", "RuntimeError")), ["--project", "Anichron.API.csproj", since, "--solution", "a.slnx", "-m", "!**/X.cs"])
            .SkipLast(2).Should().Equal("--project", "Anichron.API.csproj", "--solution", "a.slnx");

    [Fact]
    public void ARunWithoutErroredMutants_HasNothingToRetest()
    {
        var retest = () => ReportRetest.Arguments(Report(Mutant("1", "Survived")), []);

        retest.Should().Throw<ToolStopException>().WithMessage("report.json has no errored mutant to retest");
    }

    [Fact]
    public void AReportOfAnotherCheckout_IsRefused()
    {
        var retest = () => ReportRetest.Arguments(ReportOf("/elsewhere/A.cs", Mutant("1", "RuntimeError")), []);

        retest.Should().Throw<ToolStopException>()
            .WithMessage("source file not found: /elsewhere/A.cs; a retest needs the checkout the report was made in");
    }

    // Splice

    [Fact]
    public void TheRetestsResult_ReplacesOnlyTheErroredMutant_UnderItsOwnId()
    {
        var first = Report(Mutant("7", "Survived", "true"), Mutant("8", "RuntimeError"), Mutant("9", "Killed", "false"));
        var retest = Report(Mutant("1", "Killed", "true"), Mutant("2", "Killed"), Mutant("3", "Survived", "false"));

        var retested = ReportRetest.Splice(first, retest);

        Mutants(first).Should().Equal("7:Survived", "8:Killed", "9:Killed");
        retested.Should().ContainSingle().Which.File.Should().Be(source);
        retested[0].Mutant["status"]!.ToString().Should().Be("Killed");
    }

    [Theory]
    [InlineData("Survived")]
    [InlineData("NoCoverage")]
    [InlineData("Timeout")]
    [InlineData("RuntimeError")]
    public void AnyResult_ReplacesAnErroredOne(string status)
    {
        var first = Report(Mutant("8", "RuntimeError"));

        ReportRetest.Splice(first, Report(Mutant("8", status)));

        Mutants(first).Should().Equal($"8:{status}");
    }

    public static TheoryData<string> NoSingleResult => ["none", "ignored", "pending", "compile error", "two", "replacement", "mutator", "location", "file"];

    [Theory]
    [MemberData(nameof(NoSingleResult))]
    public void AnErroredMutantWithoutASingleResult_IsRefusedByName(string found)
    {
        var first = Report(Mutant("7", "RuntimeError", "true"), Mutant("8", "RuntimeError"));
        var retest = found switch
        {
            "none" => Report(Mutant("7", "Killed", "true")),
            "ignored" => Report(Mutant("7", "Killed", "true"), Mutant("8", "Ignored")),
            "pending" => Report(Mutant("7", "Killed", "true"), Mutant("8", "Pending")),
            "compile error" => Report(Mutant("7", "Killed", "true"), Mutant("8", "CompileError")),
            "two" => Report(Mutant("7", "Killed", "true"), Mutant("8", "Killed"), Mutant("9", "Killed")),
            "replacement" => Report(Mutant("7", "Killed", "true"), Mutant("8", "Killed", "false")),
            "mutator" => Report(Mutant("7", "Killed", "true"), Mutant("8", "Killed", mutator: "Logical mutation")),
            "location" => Report(Mutant("7", "Killed", "true"), At(Mutant("8", "Killed"), Location(68, 13, 68, 31))),
            _ => ReportOf("Other.cs", Mutant("8", "Killed")),
        };

        var splice = () => ReportRetest.Splice(first, retest);

        splice.Should().Throw<ToolStopException>().Which.Message.Should()
            .StartWith("retest refused: it has no single result for\n")
            .And.EndWith($"  {source}:68 Negate expression: The test host crashed or became unreachable while testing this mutant");
        Mutants(first).Should().Equal("7:RuntimeError", "8:RuntimeError");
    }

    [Fact]
    public void ATestIdWithTwoNames_IsRefused()
    {
        var splice = () => ReportRetest.Splice(WithTest(Report(Mutant("8", "RuntimeError")), "Rotates"), WithTest(Report(Mutant("8", "Killed")), "Signs in"));

        splice.Should().Throw<ToolStopException>().WithMessage("retest refused: test id t1 has more than one name");
    }

    [Fact]
    public void TheSameTestInBothReports_IsNoConflict()
    {
        var first = WithTest(Report(Mutant("8", "RuntimeError")), "Rotates");

        ReportRetest.Splice(first, WithTest(Report(Mutant("8", "Killed")), "Rotates"));

        Mutants(first).Should().Equal("8:Killed");
    }
}
