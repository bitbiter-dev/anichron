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
            { "name": "docs", "command": ["docs-guard"], "slot": "none", "calls": [] },
            { "name": "integration", "command": ["dotnet", "integration"], "slot": "heavy", "calls": [] },
            { "name": "e2e", "command": ["playwright"], "slot": "heavy", "calls": [] }
          ],
          "areas": [
            { "name": "C#", "paths": ["^src/[^/]+/.*\\.cs(proj)?$"], "checks": ["build", "schema"], "tests": ["dependents"] },
            { "name": "build settings", "paths": ["^src/[^/]+$"], "checks": ["build"], "tests": ["*"] },
            { "name": "ui", "paths": ["^ui/"], "checks": ["lint"], "mentions": ["e2e"] },
            { "name": "stories", "paths": ["^ui/stories/"], "checks": ["lint"], "mentions": ["e2e"] },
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
    public async Task ACheckWithoutASlot_RunsBeforeTheOthers_AndEachPassIsOneLine()
    {
        scene.Write("ui/stories/a.ts");
        scene.Write("README.md");
        scene.Answers["eslint"] = () =>
        {
            scene.Takes(3);
            return Printed("noise");
        };

        (await scene.VerifyAsync()).Should().Be(0);

        scene.Ran.Should().Equal("[] .: docs-guard", "[light] .: eslint");
        Output.Should().Be(
            """
            lint: ui, stories
            docs: docs
            not run: e2e (ui, stories); CI runs it, and scripts/verify.sh e2e does here
            passed docs (0 s)
            passed lint (3 s)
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
            "[light] .: dotnet build src",
            "[light] .: dotnet test --project src/Core.Tests.Unit --no-build",
            "[light] .: dotnet test --project src/Worker.Tests.Unit --no-build",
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

        scene.Ran.Should().Equal("[light] .: dotnet build src", "[light] .: dotnet test --project src/Tools.Tests.Unit --no-build");
    }

    [Fact]
    public async Task AFailedBuild_SkipsWhatNeedsIt_AndTheRestStillRuns()
    {
        scene.Write("src/Tools/A.cs");
        scene.Write("ui/a.ts");
        scene.Answers["dotnet build src"] = () => Printed("CS0103 in A.cs\n", 1);
        scene.Answers["eslint"] = () => Printed("no-var in a.ts\n", 2);

        (await scene.VerifyAsync()).Should().Be(1);

        scene.Ran.Should().Equal("[light] .: dotnet build src", "[light] .: eslint");
        Output.Should().EndWith(
            """
            FAILED build (0 s), exit 1:
            CS0103 in A.cs
            skipped test Tools.Tests.Unit: build failed
            skipped schema: build failed
            FAILED lint (0 s), exit 2:
            no-var in a.ts
            0 of 4 passed
            failed: build, lint
            skipped: test Tools.Tests.Unit, schema

            """);
    }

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

        scene.Ran.Should().Equal("[light] .: eslint");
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

        var record = JsonNode.Parse(await File.ReadAllTextAsync(Directory.EnumerateFiles(scene.Records).Single(), TestContext.Current.CancellationToken))!;
        record["whole"]!.GetValue<bool>().Should().BeTrue();
        record["checks"]!.AsArray().Select(check => check!["name"]!.GetValue<string>()).Should().Equal("build");
        record["skipped"]!.ToJsonString().Should().Be("""["test Tools.Tests.Unit","schema"]""");
        record["unknown"]!.ToJsonString().Should().Be("""["strange.bin"]""");
        record["exitCode"]!.GetValue<int>().Should().Be(1);
    }
}
