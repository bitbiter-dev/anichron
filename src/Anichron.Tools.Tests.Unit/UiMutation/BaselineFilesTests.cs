using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class BaselineFilesTests : IDisposable
{
    private readonly ScratchDirectory root = new();

    public void Dispose() => root.Dispose();

    private BaselineFiles In(string name) => new(Path.Combine(root.Path, name));

    [Fact]
    public void TheFiles_AreNamedForStryker()
    {
        var files = In("reports");

        files.Report.Should().Be(Path.Combine(root.Path, "reports", "stryker-incremental.json"));
        files.CommitFile.Should().EndWith("/stryker-incremental.commit");
        files.SetupFile.Should().EndWith("/stryker-incremental.setup");
        files.ReTestsFile.Should().EndWith("/stryker-incremental.retests");
    }

    [Fact]
    public void TheReTests_AreRecordedAsALineAndReadBack()
    {
        var files = In(".");
        files.ReTests.Should().BeNull();

        files.RecordReTests(1234);

        File.ReadAllText(files.ReTestsFile).Should().Be("1234\n");
        files.ReTests.Should().Be(1234);
    }

    [Fact]
    public void NoReTests_RemoveTheRecordedOnes()
    {
        var files = In(".");
        files.RecordReTests(5);

        files.RecordReTests(null);

        File.Exists(files.ReTestsFile).Should().BeFalse();
        In("missing").RecordReTests(null);
        Directory.Exists(In("missing").Directory).Should().BeFalse();
    }

    [Theory]
    [InlineData("abc\n", "abc")]
    [InlineData("  abc  \n\n", "abc")]
    [InlineData("\n", null)]
    [InlineData(null, null)]
    public void TheCommit_IsTheFilesTrimmedText(string? content, string? commit)
    {
        var files = In(".");
        if (content is not null)
            File.WriteAllText(files.CommitFile, content);

        files.Commit.Should().Be(commit);
    }

    [Fact]
    public void Recording_WritesTheCommitAndSetupAsLines()
    {
        var files = In(".");

        files.Record("abc", "def");

        File.ReadAllText(files.CommitFile).Should().Be("abc\n");
        File.ReadAllText(files.SetupFile).Should().Be("def\n");
    }

    [Fact]
    public void Placing_MovesTheReportWithItsCommitAndNoSetup()
    {
        var fetched = In("fetched");
        Directory.CreateDirectory(fetched.Directory);
        File.WriteAllText(fetched.Report, /*lang=json,strict*/ "{\"from\":\"fetched\"}");
        var reports = In("missing/reports");

        reports.Place(fetched, "abc");

        File.ReadAllText(reports.Report).Should().Be(/*lang=json,strict*/ "{\"from\":\"fetched\"}");
        reports.Commit.Should().Be("abc");
        fetched.Exists.Should().BeFalse();
    }

    [Fact]
    public void Placing_DropsErroredMutants_SoTheNextRunReTestsThem()
    {
        var fetched = In("fetched");
        Directory.CreateDirectory(fetched.Directory);
        File.WriteAllText(fetched.Report, /*lang=json,strict*/ """
            {
              "files": {
                "src/a.ts": { "mutants": [ { "id": "1", "status": "Killed" }, { "id": "2", "status": "RuntimeError" } ] },
                "src/b.ts": { "mutants": [ { "id": "3", "status": "RuntimeError" }, { "id": "4", "status": "Survived" } ] }
              }
            }
            """);
        var reports = In("reports");

        reports.Place(fetched, "abc");

        File.ReadAllText(reports.Report).Should().Be(
            /*lang=json,strict*/ """{"files":{"src/a.ts":{"mutants":[{"id":"1","status":"Killed"}]},"src/b.ts":{"mutants":[{"id":"4","status":"Survived"}]}}}""");
    }

    [Fact]
    public void DroppingTheUndetected_KeepsOnlyWhatATestDetectedOrNoneRanAgainst()
    {
        var files = In(".");
        File.WriteAllText(files.Report, /*lang=json,strict*/ """
            {
              "files": {
                "src/a.ts": { "mutants": [ { "id": "1", "status": "Killed" }, { "id": "2", "status": "Survived" }, { "id": "3", "status": "Timeout" } ] },
                "src/b.ts": { "mutants": [ { "id": "4", "status": "NoCoverage" }, { "id": "5", "status": "RuntimeError" }, { "id": "6", "status": "Ignored" } ] }
              }
            }
            """);

        files.DropUndetected();

        File.ReadAllText(files.Report).Should().Be(
            /*lang=json,strict*/ """{"files":{"src/a.ts":{"mutants":[{"id":"1","status":"Killed"}]},"src/b.ts":{"mutants":[{"id":"6","status":"Ignored"}]}}}""");
    }

    [Fact]
    public void PlacingWithoutACommit_RemovesTheOldOne()
    {
        var fetched = In("fetched");
        Directory.CreateDirectory(fetched.Directory);
        File.WriteAllText(fetched.Report, "{}");
        var reports = In("reports");
        Directory.CreateDirectory(reports.Directory);
        reports.Record("old", "old");
        File.WriteAllText(reports.Report, /*lang=json,strict*/ "{\"old\":1}");

        reports.Place(fetched, null);

        File.ReadAllText(reports.Report).Should().Be("{}");
        File.Exists(reports.CommitFile).Should().BeFalse();
        File.Exists(reports.SetupFile).Should().BeFalse();
    }

    [Fact]
    public void Discarding_DeletesTheReportAndAllRecordedWithIt()
    {
        var files = In(".");
        File.WriteAllText(files.Report, "{}");
        files.Record("abc", "def");
        files.RecordReTests(3);

        files.Discard();

        Directory.EnumerateFiles(files.Directory).Should().BeEmpty();
    }

    [Fact]
    public void DiscardingWhereThereIsNothing_DoesNothing()
    {
        var files = In("missing");

        files.Discard();

        Directory.Exists(files.Directory).Should().BeFalse();
    }

    [Fact]
    public void AReportRewrittenAfterItWasPinned_IsWritten()
    {
        var files = In(".");
        File.WriteAllText(files.Report, "{}");

        files.Pin();
        files.WrittenSincePinned.Should().BeFalse();
        File.WriteAllText(files.Report, /*lang=json,strict*/ "{\"run\":1}");

        files.WrittenSincePinned.Should().BeTrue();
    }

    [Fact]
    public void PinningNoReport_LeavesNone()
    {
        var files = In(".");

        files.Pin();

        files.Exists.Should().BeFalse();
        files.WrittenSincePinned.Should().BeFalse();
    }
}
