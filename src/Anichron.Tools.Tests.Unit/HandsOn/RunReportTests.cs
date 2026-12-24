using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class RunReportTests : IDisposable
{
    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "hands-on-reports-");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task ADevicesReports_AreItsJsonFiles_OldestFirst()
    {
        var phone = Path.Combine(folder.Path, "phone");
        Directory.CreateDirectory(Path.Combine(phone, "20260102T000000Z"));
        foreach (var day in new[] { "02", "01" })
            await File.WriteAllTextAsync(Path.Combine(phone, $"202601{day}T000000Z.json"), HandsOnFixture.Unfinished(day: day), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(phone, "notes.txt"), "not a report", TestContext.Current.CancellationToken);

        var reports = new ReportFolder(folder.Path);

        reports.Of("phone").Select(report => report.Started).Should().Equal("2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z");
        reports.Of("laptop").Should().BeEmpty();
    }
    [Fact]
    public void OfSeveralDoneAreas_EachIsDone_AndNoOther()
    {
        var report = new RunReport("report.json", JsonNode.Parse("""{"areasDone":["session","home"]}""")!.AsObject());

        report.IsAreaDone("session").Should().BeTrue();
        report.IsAreaDone("home").Should().BeTrue();
        report.IsAreaDone("search").Should().BeFalse();
    }
}
