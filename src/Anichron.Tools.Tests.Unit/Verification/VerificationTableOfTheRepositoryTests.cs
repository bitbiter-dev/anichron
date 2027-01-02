using Anichron.Testing.Files;
using Anichron.Tools.Dod;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Verification;
using System.Text.RegularExpressions;
using Check = Anichron.Tools.Verification.Check;
using DefinitionCheck = Anichron.Tools.Dod.Check;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary><c>scripts/verification.json</c> against the repository it describes.</summary>
public sealed partial class VerificationTableOfTheRepositoryTests
{
    private static string TableFile => RepositoryFile.Find(VerificationTable.File);

    private static string Root => Path.GetDirectoryName(Path.GetDirectoryName(TableFile))!;

    private static VerificationTable Table => VerificationTable.Parse(File.ReadAllText(TableFile));

    [Fact]
    public async Task EveryTrackedFile_IsInAnArea()
    {
        await using var runner = new BoundedRunner();
        var files = await new GitCli(runner, Root, TextWriter.Null).TrackedAsync(".", TestContext.Current.CancellationToken);

        files.Should().Contain(VerificationTable.File);
        Table.Select(files).Unknown.Should().BeEmpty("a new kind of file needs an area in {0}, or a place in its last one", VerificationTable.File);
    }

    [Fact]
    public async Task EveryFileTheDefinitionOfDoneCheckReads_SelectsIt()
    {
        await using var runner = new BoundedRunner();
        var files = await new GitCli(runner, Root, TextWriter.Null).TrackedAsync(".", TestContext.Current.CancellationToken);
        var triggers = TriggerTable.Parse(
            await File.ReadAllTextAsync(Path.Combine(Root, Definition.TriggersPath), TestContext.Current.CancellationToken));

        var read = files.Where(file => triggers.InArea(DefinitionCheck.Gate, file) && !triggers.IgnoresLines(file)).ToList();

        read.Should().Contain("src/Anichron.UI/eslint.config.js");
        read.Where(file => !Table.Select([file]).Checks.Any(check => check.Name == "dod"))
            .Should().BeEmpty("scripts/dod.sh check reads each, so {0} selects dod for it", VerificationTable.File);
    }

    [Fact]
    public void EveryNamedTestProject_IsAUnitTestProject()
        => Table.Areas.SelectMany(area => area.Tests).Except([UnitTests.All, UnitTests.Dependents])
            .Should().BeSubsetOf(ProjectReferences.UnitTests(Path.Combine(Root, "src")));

    [Fact]
    public void TheWholeRun_HoldsNoHeavyCheck()
        => Table.Areas.SelectMany(area => area.Checks).Select(name => Table.Named(name).Slot).Should().NotContain([Slot.Heavy, Slot.Own]);

    /// <summary>A build writes all of <c>src/.artifacts</c>, so no check that reads it runs beside one.</summary>
    [Fact]
    public void EveryCheckOfTheWholeRunThatReadsTheBuildOutput_WaitsForTheBuild()
    {
        string[] picked = [.. Table.Areas.SelectMany(area => area.Checks), UnitTests.Check];
        var readers = Table.Checks.Where(check => picked.Contains(check.Name) && check.Name != "build" && RunsDotnet(check)).ToList();

        readers.Select(check => check.Name).Should().BeEquivalentTo("mutation-setup", "test", "schema", "openapi", "format", "script-tests");
        readers.Should().OnlyContain(check => check.Earlier.Contains("build"));
    }

    /// <summary>Whether a check runs <c>dotnet</c> on the projects: itself, by its script, or by the scripts it tests.</summary>
    /// <param name="check">The check.</param>
    private static bool RunsDotnet(Check check)
        => check.Command[0] == "dotnet" || check.Name == "script-tests" || (check.Command[0].StartsWith("scripts/", StringComparison.Ordinal) && ScriptRunsDotnet(check.Command[0]));

    private static bool ScriptRunsDotnet(string script)
        => File.ReadLines(Path.Combine(Root, script)).Any(line => !line.StartsWith('#') && DotnetCall().IsMatch(line));

    [GeneratedRegex(@"\bdotnet (build|msbuild|run|ef|test|format|restore)\b|\bmutation-targets\.sh\b")]
    private static partial Regex DotnetCall();

    [Fact]
    public void OnlyTheE2ETests_GetAStack_InTheHeavySlot()
        => Table.Checks.Where(check => check.Stack).Should().ContainSingle().Which.Should().Match<Check>(check => check.Name == "e2e" && check.Slot == Slot.Heavy);

    [Fact]
    public void NoCheck_RunsStrykerItself()
        => Table.Checks.SelectMany(check => check.Command).Should().NotContain(word => word.Contains("stryker", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void EveryCheck_ReplacesADirectCall_AndNoCallHasTwo()
    {
        Table.Checks.Should().OnlyContain(check => check.Calls.Count > 0);
        Table.Checks.SelectMany(check => check.Calls).Select(call => string.Join(' ', call)).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData("src/Anichron.Core/Domain/User.cs", "mutation-setup", "build", "test", "schema", "openapi", "format")]
    [InlineData("src/Anichron.Tools/Lines.cs", "dod", "mutation-setup", "build", "test", "format")]
    [InlineData("src/Directory.Build.props", "dod", "build", "test", "schema", "openapi", "format", "script-tests")]
    [InlineData("LICENSE")]
    [InlineData("docs/architecture/ingestion.md", "docs", "dod")]
    public void AFile_SelectsWhatJudgesIt(string file, params string[] checks)
        => Table.Select([file]).Checks.Select(check => check.Name).Should().Equal(checks);

    [Theory]
    [InlineData("src/Anichron.UI/package.json", "mutation-setup")]
    [InlineData("scripts/testbed.sh", "hands-on")]
    [InlineData("tools/media/testbed.py", "hands-on")]
    [InlineData("src/Anichron.Tools/HandsOn/Checks.cs", "hands-on")]
    [InlineData("scripts/docs-guard.sh", "docs")]
    [InlineData("scripts/compose-guard.sh", "compose")]
    [InlineData("scripts/node-pins.sh", "node-pins")]
    [InlineData("scripts/tool-versions.sh", "tool-versions")]
    [InlineData("scripts/browser-support.sh", "browser-table")]
    [InlineData("scripts/lfs-pointers.sh", "lfs-pointers")]
    [InlineData("src/Anichron.Tools/Dod/Check.cs", "dod")]
    [InlineData(".github/workflows/ci.yml", "dod")]
    [InlineData(".husky/task-runner.json", "dod")]
    [InlineData("src/Anichron.UI/e2e/media/mira/lighthouse.jpg", "lfs-pointers")]
    [InlineData("src/Anichron.UI/src/design/photo.jpg", "lfs-pointers")]
    [InlineData("src/Anichron.API.Tests.Unit/TestWebRoot/icon.png", "lfs-pointers")]
    [InlineData("src/Anichron.Tools.Tests.Unit/Anichron.Tools.Tests.Unit.csproj", "script-tests")]
    [InlineData(".github/PULL_REQUEST_TEMPLATE.md", "docs")]
    public void AFileACheckReads_SelectsThatCheck(string file, string check)
        => Table.Select([file]).Checks.Select(picked => picked.Name).Should().Contain(check);

    [Theory]
    [InlineData(Definition.TriggersPath)]
    [InlineData("scripts/processes.sh")]
    public void AFileTheToolsTestsRead_SelectsThem(string file)
        => Table.Areas.Where(area => area.Holds(file)).SelectMany(area => area.Tests).Should().Contain("Anichron.Tools.Tests.Unit");

    [Fact]
    public void MarkdownUnderSrc_IsNoDocument()
        => Table.Areas.Single(area => area.Name == "documents").Holds("src/Anichron.API/Notes.md").Should().BeFalse();
}
