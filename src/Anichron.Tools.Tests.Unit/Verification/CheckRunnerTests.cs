using Anichron.Tools.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary><c>scripts/verify.sh &lt;check&gt;</c>.</summary>
public sealed class CheckRunnerTests : IAsyncLifetime
{
    private const string table = /*lang=json,strict*/ """
        {
          "checks": [
            { "name": "lint", "command": ["eslint"], "all": ["."], "fix": ["--fix"], "targets": "files", "directory": "ui", "slot": "light", "calls": [] },
            { "name": "test", "command": ["dotnet", "test"], "all": ["--solution", "src"], "targets": "project", "slot": "light", "calls": [] },
            { "name": "types", "command": ["tsc"], "slot": "none", "calls": [] },
            { "name": "e2e", "command": ["playwright"], "slot": "heavy", "calls": [] },
            { "name": "mutation", "command": ["scripts/mutation-changed.sh"], "slot": "own", "calls": [] }
          ],
          "areas": []
        }
        """;

    private VerifyScene scene = null!;

    public async ValueTask InitializeAsync() => scene = await VerifyScene.CreateAsync(table);

    public ValueTask DisposeAsync() => scene.DisposeAsync();

    private JsonNode Record() => JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(scene.Records).Should().ContainSingle().Which))!;

    [Theory]
    [InlineData("lint", "[light] ui: eslint .")]
    [InlineData("test", "[light] .: dotnet test --solution src")]
    [InlineData("types", "[] .: tsc")]
    [InlineData("e2e", "[heavy] .: playwright")]
    [InlineData("mutation", "[] .: until it stops: <checkout>/scripts/mutation-changed.sh")]
    public async Task ACheck_RunsUnderItsOwnLockOnly(string check, string ran)
    {
        (await scene.VerifyAsync(check)).Should().Be(0);

        scene.Ran.Should().Equal(ran);
        scene.Log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task AFixOfNamedFiles_IsReadFromTheCallersDirectory()
    {
        scene.Write("ui/src/a.ts");

        (await scene.VerifyInAsync("ui/src", "lint", "--fix", "a.ts", "--", "--quiet")).Should().Be(0);

        scene.Ran.Should().Equal("[] ui: eslint --fix src/a.ts --quiet");
    }

    [Fact]
    public async Task SeveralFiles_AreCheckedInOneRun()
    {
        scene.Write("ui/a.ts");
        scene.Write("ui/b.ts");

        (await scene.VerifyAsync("lint", "ui/a.ts", "ui/b.ts")).Should().Be(0);

        scene.Ran.Should().Equal("[] ui: eslint a.ts b.ts");
    }

    [Fact]
    public async Task OthersWaitingForItsSlot_ReadWhichCheckHoldsIt()
    {
        await scene.VerifyAsync("lint");

        scene.Holding.Should().Equal("verify lint\n");
    }

    [Fact]
    public async Task ItsExitCode_IsTheCommands()
    {
        scene.Answers["tsc"] = () => new ProcessResult(7, "", "");

        (await scene.VerifyAsync("types")).Should().Be(7);
    }

    [Fact]
    public async Task SeveralTestProjects_RunOneByOne_AndTheFirstFailureIsTheExitCode()
    {
        scene.Answers["dotnet test --project src/B.Tests.Unit"] = () => new ProcessResult(2, "", "");
        scene.Answers["dotnet test --project src/C.Tests.Unit"] = () => new ProcessResult(8, "", "");

        (await scene.VerifyAsync("test", "A.Tests.Unit", "B.Tests.Unit", "C.Tests.Unit", "D.Tests.Unit")).Should().Be(2);

        scene.Ran.Should().Equal("ABCD".Select(project => $"[light] .: dotnet test --project src/{project}.Tests.Unit"));
        Record()["checks"]!.AsArray().Should().HaveCount(4);
    }

    [Fact]
    public async Task ACommandThatIsNotInstalled_FailsTheCheck()
    {
        scene.Answers["tsc"] = VerifyScene.Missing;

        (await scene.VerifyAsync("types")).Should().Be(127);

        scene.Log.ToString().Should().StartWith("verify: cannot start tsc: ");
        Record()["checks"]![0]!["exitCode"]!.GetValue<int>().Should().Be(127);
    }

    [Theory]
    [InlineData("verify: no check is called lnt; there are lint, test, types, e2e, mutation\n", "lnt")]
    [InlineData("verify: unknown option --quiet; a flag of the check's own command goes after --\n", "lint", "--quiet")]
    [InlineData("verify: types has no --fix\n", "types", "--fix")]
    public async Task AUsageError_RunsNothing(string said, params string[] arguments)
    {
        (await scene.VerifyAsync(arguments)).Should().Be(2);

        scene.Log.ToString().Should().Be(said);
        scene.Ran.Should().BeEmpty();
        Directory.Exists(scene.Records).Should().BeFalse();
    }

    [Fact]
    public async Task ARun_IsRecorded()
    {
        scene.Answers["eslint"] = () =>
        {
            scene.Takes(2.5);
            return new ProcessResult(1, "", "");
        };
        var started = scene.Clock.GetUtcNow();
        var commit = await scene.GitAsync("rev-parse", "HEAD");

        await scene.VerifyAsync("lint");

        Path.GetFileName(Directory.EnumerateFiles(scene.Records).Single()).Should().MatchRegex($@"^\d{{8}}T\d{{6}}-{Environment.ProcessId}\.json$");
        var record = Record().AsObject();
        record["started"]!.GetValue<DateTimeOffset>().Should().Be(started);
        record.Remove("started");
        var check = record["checks"]![0]!.AsObject();
        check["asked"]!.GetValue<DateTimeOffset>().Should().Be(started);
        check.Remove("asked");
        record.ToJsonString().Should().Be(
            $$"""{"branch":"feature","commit":"{{commit}}","uncommitted":false,"whole":false,"checks":[{"name":"lint","slot":"light","waited":0,"seconds":2.5,"exitCode":1}],"skipped":[],"unknown":[],"exitCode":1}""");
    }

    [Fact]
    public async Task ARunASignalEnds_IsRecordedWithoutAnExitCode()
    {
        scene.Answers["eslint"] = scene.Interrupted;

        (await scene.VerifyAsync("lint")).Should().Be(Dispatched.SignalCode);

        var record = Record().AsObject();
        record["exitCode"].Should().BeNull();
        var check = record["checks"]!.AsArray().Should().ContainSingle().Which!;
        check["seconds"]!.GetValue<double>().Should().Be(0);
        check.AsObject().ContainsKey("exitCode").Should().BeTrue();
        check["exitCode"].Should().BeNull();
    }

    [Fact]
    public async Task UncommittedFiles_AreSaidInTheRecord()
    {
        scene.Write("new.txt");

        await scene.VerifyAsync("types");

        Record()["uncommitted"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task ARecordThatCannotBeWritten_IsSaidAndChangesNothing()
    {
        await File.WriteAllTextAsync(scene.Records, "", TestContext.Current.CancellationToken);

        (await scene.VerifyAsync("types")).Should().Be(0);

        scene.Log.ToString().Should().StartWith("verify: not recorded: ");
    }
}
