using Anichron.Tools.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary><c>scripts/verify.sh</c> without a check.</summary>
public sealed class WholeRunTests : IAsyncLifetime
{
    private const string table = /*lang=json,strict*/ """
        {
          "checks": [
            { "name": "build", "command": ["dotnet", "build", "src"], "slot": "light", "calls": [] },
            { "name": "test", "command": ["dotnet", "test"], "all": ["--solution", "src"], "targets": "project", "after": "build", "slot": "light", "calls": [] },
            { "name": "schema", "command": ["derive"], "after": "build", "slot": "none", "calls": [] },
            { "name": "lint", "command": ["eslint"], "slot": "light", "calls": [] },
            { "name": "format", "command": ["dotnet", "format"], "waitsFor": "build", "slot": "light", "calls": [] },
            { "name": "publish", "command": ["publish"], "after": "schema", "slot": "none", "calls": [] },
            { "name": "docs", "command": ["docs-guard"], "slot": "none", "calls": [] },
            { "name": "integration", "command": ["dotnet", "integration"], "slot": "heavy", "calls": [] },
            { "name": "e2e", "command": ["playwright"], "slot": "heavy", "calls": [] }
          ],
          "areas": [
            { "name": "C#", "paths": ["^src/[^/]+/.*\\.cs(proj)?$"], "checks": ["build", "schema"], "tests": ["dependents"] },
            { "name": "build settings", "paths": ["^src/[^/]+$"], "checks": ["build"], "tests": ["*"] },
            { "name": "ui", "paths": ["^ui/"], "checks": ["lint"], "mentions": ["e2e"] },
            { "name": "stories", "paths": ["^ui/stories/"], "checks": ["lint"], "mentions": ["e2e"] },
            { "name": "formatted", "paths": ["^formatted/"], "checks": ["format"] },
            { "name": "published", "paths": ["^published/"], "checks": ["publish"] },
            { "name": "docs", "paths": ["\\.md$"], "checks": ["docs"] },
            { "name": "lock script", "paths": ["^lock\\.sh$"], "checks": [], "tests": ["Tools.Tests.Unit"] },
            { "name": "nothing to check", "paths": ["^LICENSE$", "\\.json$"], "checks": [] }
          ]
        }
        """;

    private VerifyScene scene = null!;

    public async ValueTask InitializeAsync()
    {
        scene = await VerifyScene.CreateAsync(table);
        Project("Core");
        Project("Worker", "Core");
        Project("Tools");
        Project("Core.Tests.Unit", "Core");
        Project("Worker.Tests.Unit", "Worker");
        Project("Tools.Tests.Unit", "Tools");
        Project("Anichron.Tests.Integration", "Worker");
        scene.Write("src/Anichron.Tests.Integration/FrameTests.cs", "var frames = new FrameReader();");
        scene.Write("src/Anichron.Tests.Integration/OtherTests.cs", "var other = 1;");
        scene.Write("src/Anichron.Tests.Integration/notes.txt", "Frame");
        await scene.GitAsync("add", "-A");
        await scene.GitAsync("commit", "-q", "-m", "projects");
        await scene.GitAsync("update-ref", "refs/remotes/origin/master", "HEAD");
    }

    public ValueTask DisposeAsync() => scene.DisposeAsync();

    private void Project(string name, params string[] references)
        => scene.Write(
            $"src/{name}/{name}.csproj",
            $"<Project><ItemGroup>{string.Concat(references.Select(to => $"<ProjectReference Include=\"..\\{to}\\{to}.csproj\" />"))}</ItemGroup></Project>");

    private string Output => scene.Output.ToString();

    [Fact]
    public async Task ALightCheck_RunsInATurnProcess_AndEachPassIsOneLine()
    {
        scene.Write("ui/stories/a.ts");
        scene.Write("README.md");
        scene.Answers["eslint"] = () =>
        {
            scene.Takes(3);
            return Printed("noise");
        };

        (await scene.VerifyAsync()).Should().Be(0);

        scene.Ran.Should().Equal("[light-turn verify lint] .: eslint", "[] .: docs-guard");
        Output.Should().Be(
            """
            lint: ui, stories
            docs: docs
            not run: e2e (ui, stories); CI runs it, and scripts/verify.sh e2e does here
            passed lint (3 s)
            passed docs (0 s)
            2 of 2 passed

            """);
    }

    private static ProcessResult Printed(string output, int exitCode = 0) => new(exitCode, output, "");

    [Fact]
    public async Task ACommittedChange_RunsTheTestsOfEveryProjectBuiltFromIt_AfterOneBuild()
    {
        scene.Write("src/Core/A.cs");
        await scene.GitAsync("add", "-A");
        await scene.GitAsync("commit", "-q", "-m", "core");

        (await scene.VerifyAsync()).Should().Be(0);

        scene.Ran.Should().Equal(
            "[light-turn verify build] .: dotnet build src",
            "[light-turn verify test Core.Tests.Unit] .: dotnet test --project src/Core.Tests.Unit --no-build",
            "[light-turn verify test Worker.Tests.Unit] .: dotnet test --project src/Worker.Tests.Unit --no-build",
            "[] .: derive");
        Output.Should().StartWith("build: C#\ntest Core.Tests.Unit, Worker.Tests.Unit: C#\nschema: C#\n");
    }

    [Fact]
    public async Task ACheckThatIsNotInstalled_FailsWithTheReasonInItsOutput()
    {
        scene.Write("ui/a.ts");
        scene.Answers["eslint"] = VerifyScene.Missing;

        (await scene.VerifyAsync()).Should().Be(1);

        Output.Should().Contain("FAILED lint (0 s), exit 127:\ncannot start eslint: ");
        scene.Log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ABuildSetting_RunsEveryUnitTestProject()
    {
        scene.Write("src/global.props");

        await scene.VerifyAsync();

        scene.Ran.Where(ran => ran.Contains("dotnet test", StringComparison.Ordinal)).Should().HaveCount(3);
    }

    [Fact]
    public async Task AFileAUnitTestReads_RunsThatProjectsTestsAfterTheBuild()
    {
        scene.Write("lock.sh");

        await scene.VerifyAsync();

        scene.Ran.Should().Equal("[light-turn verify build] .: dotnet build src", "[light-turn verify test Tools.Tests.Unit] .: dotnet test --project src/Tools.Tests.Unit --no-build");
    }

    [Fact]
    public async Task AFailedBuild_SkipsWhatNeedsIt_AndTheRestStillRuns()
    {
        scene.Write("src/Tools/A.cs");
        scene.Write("ui/a.ts");
        scene.Answers["dotnet build src"] = () => Printed("CS0103 in A.cs\n", 1);
        scene.Answers["eslint"] = () => Printed("no-var in a.ts\n", 2);

        (await scene.VerifyAsync()).Should().Be(1);

        scene.Ran.Should().Equal("[light-turn verify build] .: dotnet build src", "[light-turn verify lint] .: eslint");
        Output.Should().EndWith(
            """
            FAILED build (0 s), exit 1:
            CS0103 in A.cs
            skipped test Tools.Tests.Unit: build did not pass
            skipped schema: build did not pass
            FAILED lint (0 s), exit 2:
            no-var in a.ts
            0 of 4 passed
            failed: build, lint
            skipped: test Tools.Tests.Unit, schema

            """);
    }

    [Fact]
    public async Task ChecksThatDependOnNothing_RunAtTheSameTime_AndAreSaidAsTheyEnd()
    {
        scene.Write("ui/a.ts");
        scene.Write("README.md");
        scene.Write("formatted/a.cs");
        var (lint, format, docs) = (scene.Hold("eslint"), scene.Hold("dotnet format"), scene.Hold("docs-guard"));

        var run = scene.StartAsync();
        await Task.WhenAll(lint.StartedAsync(), format.StartedAsync(), docs.StartedAsync());
        await docs.EndAsync();
        await scene.SaysAsync("passed docs");
        await format.EndAsync();
        await scene.SaysAsync("passed format");
        await lint.EndAsync();

        (await run).Should().Be(0);
        Output.Should().EndWith("passed docs (0 s)\npassed format (0 s)\npassed lint (0 s)\n3 of 3 passed\n");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ACheckThatWaitsForTheBuild_StartsOnceThatHasEnded_PassedOrNot(int buildsExitCode)
    {
        scene.Write("lock.sh");
        scene.Write("formatted/a.cs");
        scene.Write("README.md");
        var (build, docs) = (scene.Hold("dotnet build src"), scene.Hold("docs-guard"));

        var run = scene.StartAsync();
        await docs.StartedAsync();
        scene.Ran.Should().Equal("[light-turn verify build] .: dotnet build src", "[] .: docs-guard");
        await docs.EndAsync();
        await scene.SaysAsync("passed docs");
        scene.Ran.Should().HaveCount(2);
        await build.EndAsync(buildsExitCode);

        (await run).Should().Be(buildsExitCode);
        scene.Ran.Skip(2).Where(ran => !ran.Contains("dotnet test", StringComparison.Ordinal)).Should().Equal("[light-turn verify format] .: dotnet format");
    }

    [Fact]
    public async Task ACheckAfterASkippedOne_IsSkippedToo()
    {
        scene.Write("src/Core/A.cs");
        scene.Write("published/a");
        scene.Answers["dotnet build src"] = () => Printed("", 1);

        await scene.VerifyAsync();

        scene.Ran.Should().Equal("[light-turn verify build] .: dotnet build src");
        Output.Should().Contain("skipped schema: build did not pass\nskipped publish: schema did not pass\n0 of 5 passed\nfailed: build\n");
    }

    [Fact]
    public async Task TwoFailuresThatOverlap_ArePrintedWhole_AndListedInTheTablesOrder()
    {
        scene.Write("ui/a.ts");
        scene.Write("README.md");
        var (lint, docs) = (scene.Hold("eslint"), scene.Hold("docs-guard"));

        var run = scene.StartAsync();
        await lint.PrintsAsync("lint 1\n");
        await docs.PrintsAsync("docs 1\n");
        await lint.PrintsAsync("lint 2");
        await docs.PrintsAsync("docs 2\n");
        await docs.EndAsync(3);
        await scene.SaysAsync("FAILED docs");
        await lint.EndAsync(2);

        (await run).Should().Be(1);
        Output.Should().EndWith(
            """
            FAILED docs (0 s), exit 3:
            docs 1
            docs 2
            FAILED lint (0 s), exit 2:
            lint 1
            lint 2
            0 of 2 passed
            failed: lint, docs

            """);
    }

    [Fact]
    public async Task ATurnsLines_AreSaidAtOnceWithTheChecksName_AndGiveTheTimeItWaited()
    {
        scene.Write("ui/a.ts");
        scene.Write("formatted/a.cs");
        var (lint, format) = (scene.Hold("eslint"), scene.Hold("dotnet format"));

        var run = scene.StartAsync();
        await format.StartedAsync();
        await lint.PrintsAsync("light-turn: skipped process 7 in the light queue, which has exited\n");
        await format.PrintsAsync("light-turn: waiting for the light lock, be");
        scene.Takes(1);
        await format.PrintsAsync("hind 1, held by process 8: verify lint\n");
        scene.Log.ToString().Should().Be(
            """
            verify: lint: skipped process 7 in the light queue, which has exited
            verify: format: waiting for the light lock, behind 1, held by process 8: verify lint

            """);
        scene.Takes(3);
        await lint.PrintsAsync("a warning\nlight-turn: a line of the check\n");
        await lint.EndAsync(1);
        await format.PrintsAsync("light-turn: took the light lock\nlight-turn: a line of the check\n");
        scene.Takes(2);
        await format.EndAsync(1);

        (await run).Should().Be(1);
        scene.Log.ToString().Should().EndWith("verify: format: took the light lock\n").And.NotContain("a line of the check");
        Output.Should().Contain(
            """
            FAILED lint (4 s), exit 1:
            a warning
            light-turn: a line of the check
            FAILED format (2 s), exit 1:
            light-turn: a line of the check

            """);
        var checks = Record()["checks"]!.AsArray();
        checks.Select(check => $"{check!["name"]} {check["waited"]} {check["seconds"]}").Should().Equal("lint 0 4", "format 4 2");
        checks.Select(check => check!["asked"]!.GetValue<DateTimeOffset>()).Should().AllBeEquivalentTo(scene.Clock.GetUtcNow() - TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task ASignal_StopsEveryCheck_AndTheRunWaitsForAllAndRecordsThem()
    {
        scene.Write("ui/a.ts");
        scene.Write("lock.sh");
        scene.Write("README.md");
        var (build, lint, docs) = (scene.Hold("dotnet build src", outlastsTheSignal: true), scene.Hold("eslint"), scene.Hold("docs-guard"));
        var run = scene.StartAsync();
        await Task.WhenAll(build.StartedAsync(), lint.StartedAsync(), docs.StartedAsync());
        await lint.PrintsAsync("light-turn: waiting for the light lock, behind 1, held by process 8: verify build\n");
        scene.Takes(5);

        await scene.SignalAsync();
        await build.SignalledAsync();
        run.IsCompleted.Should().BeFalse();
        await build.EndAsync();

        (await run).Should().Be(Dispatched.SignalCode);
        Record()["exitCode"].Should().BeNull();
        Record()["checks"]!.AsArray().Select(check => $"{check!["name"]} {check["waited"]} {check["seconds"]} {check["exitCode"]}")
            .Should().BeEquivalentTo("build 0 5 ", "lint 5 0 ", "docs 0 5 ");
        scene.Ran.Should().HaveCount(3);
        scene.Log.ToString().Should().NotContain("has gone");
    }

    [Fact]
    public async Task ASignalThatEndsACheckToo_StopsTheRun_AndIsNoFailureOfTheCheck()
    {
        scene.Write("README.md");
        scene.Answers["docs-guard"] = scene.CutShort(() => { });

        (await scene.VerifyAsync()).Should().Be(Dispatched.SignalCode);

        Output.Should().Be("docs: docs\n");
        scene.Log.ToString().Should().Be("verify: stopped by a signal\n");
    }

    [Fact]
    public async Task AFailuresOnlyLine_IsPrinted_ThoughNothingEndsIt()
    {
        scene.Write("ui/a.ts");
        scene.Answers["eslint"] = () => Printed("no config", 2);

        await scene.VerifyAsync();

        Output.Should().Contain("FAILED lint (0 s), exit 2:\nno config\n");
    }

    [Fact]
    public async Task ACheckWithoutASlotThatIsNotInstalled_SaysSoAsItsOwnOutput()
    {
        scene.Write("README.md");
        scene.Answers["docs-guard"] = VerifyScene.Missing;

        await scene.VerifyAsync();

        Output.Should().Contain("FAILED docs (0 s), exit 127:\ncannot start docs-guard: ");
        scene.Log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ARunWhoseCallerHasGone_StopsEveryCheck()
    {
        scene.Write("ui/a.ts");
        scene.Write("README.md");
        var (lint, docs) = (scene.Hold("eslint"), scene.Hold("docs-guard"));
        var run = scene.StartAsync();
        await Task.WhenAll(lint.StartedAsync(), docs.StartedAsync());

        scene.CallerGone = true;
        scene.Takes(1);

        (await run).Should().Be(1);
        await Task.WhenAll(lint.SignalledAsync(), docs.SignalledAsync());
        scene.Log.ToString().Should().Be("verify: the process that started this run has gone, so it stops\n");
        Record()["checks"]!.AsArray().Should().HaveCount(2);
    }

    [Theory]
    [InlineData("ui/a.ts", true)]
    [InlineData("README.md", false)]
    public async Task TheTimeTheBranchsWorkBegan_IsKeptBeforeALightCheckAsksForItsSlot(string changed, bool kept)
    {
        scene.Write("README.md");
        scene.Write(changed);

        await scene.VerifyAsync();

        (await scene.GitAsync("config", "--list")).Contains("anichronsince=", StringComparison.Ordinal).Should().Be(kept);
    }

    [Fact]
    public async Task ACheckThatBreaksTheRun_StopsTheOthers_AndTheRunIsRecorded()
    {
        scene.Write("ui/a.ts");
        scene.Write("README.md");
        var (lint, docs) = (scene.Hold("eslint"), scene.Hold("docs-guard"));
        var run = scene.StartAsync();
        await Task.WhenAll(lint.StartedAsync(), docs.StartedAsync());

        await docs.FailAsync(new IOException("no more processes"));

        await FluentActions.Awaiting(() => run.WaitAsync(CancellationToken.None)).Should().ThrowAsync<IOException>();
        await lint.SignalledAsync();
        Record()["checks"]!.AsArray().Select(check => check!["name"]!.GetValue<string>()).Should().Equal("docs", "lint");
    }

    private JsonNode Record() => JsonNode.Parse(File.ReadAllText(Directory.EnumerateFiles(scene.Records).Should().ContainSingle().Which))!;

    [Fact]
    public async Task AFileInNoArea_FailsTheRunAndIsNamed_AfterTheOtherChecks()
    {
        scene.Write("strange.bin");
        scene.Write("README.md");

        (await scene.VerifyAsync()).Should().Be(1);

        scene.Ran.Should().Equal("[] .: docs-guard");
        Output.Should().StartWith("docs: docs\n").And.EndWith("failed: strange.bin is in no area of scripts/verification.json\n");
    }

    [Fact]
    public async Task ADeletedFile_CountsAsChanged()
    {
        scene.Write("ui/a.ts");
        await scene.GitAsync("add", "-A");
        await scene.GitAsync("commit", "-q", "-m", "ui");
        await scene.GitAsync("update-ref", "refs/remotes/origin/master", "HEAD");
        File.Delete(Path.Combine(scene.Checkout, "ui/a.ts"));

        await scene.VerifyAsync();

        scene.Ran.Should().Equal("[light-turn verify lint] .: eslint");
    }

    [Fact]
    public async Task AChangeThatNeedsNoCheck_Passes()
    {
        scene.Write("LICENSE");

        (await scene.VerifyAsync()).Should().Be(0);

        Output.Should().Be("nothing to check\n");
    }

    [Theory]
    [InlineData("src/Core/FrameReader.cs", "internal sealed class FrameReader;", true)]
    [InlineData("src/Core/FrameReader.cs", "public record struct FrameReader(int A);", true)]
    [InlineData("src/Core/Frame.cs", "internal sealed class Frame;", false)]
    [InlineData("src/Core/Rows.cs", "// Stryker disable all\ninternal sealed class Rows;", true)]
    [InlineData("ui/FrameReader.ts", "class FrameReader {}", false)]
    public async Task CodeTheIntegrationTestsReach_MentionsThem(string file, string text, bool mentioned)
    {
        scene.Write(file, text);

        await scene.VerifyAsync();

        Output.Contains("not run: integration (code its tests reach); CI runs it", StringComparison.Ordinal).Should().Be(mentioned);
        scene.Ran.Should().NotContain(ran => ran.Contains("integration", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithoutAMergeBase_NothingRuns()
    {
        await scene.GitAsync("update-ref", "-d", "refs/remotes/origin/master");

        (await scene.VerifyAsync()).Should().Be(2);

        scene.Log.ToString().Should().Be("verify: no merge-base with origin/master; fetch it first\n");
    }

    [Fact]
    public async Task TheRun_IsRecordedAsWhole_WithWhatItLeftOut()
    {
        scene.Write("src/Tools/A.cs");
        scene.Write("strange.bin");
        scene.Answers["dotnet build src"] = () => Printed("", 1);

        await scene.VerifyAsync();

        var record = Record();
        record["whole"]!.GetValue<bool>().Should().BeTrue();
        record["checks"]!.AsArray().Select(check => check!["name"]!.GetValue<string>()).Should().Equal("build");
        record["skipped"]!.ToJsonString().Should().Be("""["test Tools.Tests.Unit","schema"]""");
        record["unknown"]!.ToJsonString().Should().Be("""["strange.bin"]""");
        record["exitCode"]!.GetValue<int>().Should().Be(1);
    }
}
