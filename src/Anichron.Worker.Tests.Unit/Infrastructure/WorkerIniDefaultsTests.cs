using Anichron.Worker.Infrastructure;

namespace Anichron.Worker.Tests.Unit.Infrastructure;

public sealed class WorkerIniDefaultsTests
{
    [Fact]
    public void Entries_HaveTheDocumentedDefaults()
    {
        var entries = WorkerIniDefaults.Entries.Select(e => (e.Section, e.Key, Value: e.DefaultValue()));

        entries.Should().Equal(
            ("Worker", "User", ""),
            ("Worker", "ExcludedDirectories", ""),
            ("Worker", "MaxConcurrentFiles", "4"),
            ("Worker", "IngestionRetryMaxDays", "7"),
            ("Worker", "WorkPollIntervalSeconds", "5"),
            ("Worker", "WorkHeartbeatSeconds", "2"),
            ("Worker", "WorkLeaseSeconds", "60"),
            ("Worker", "WorkCancelGraceSeconds", "20"),
            ("Worker", "WorkMaxStalls", "3"),
            ("Worker", "WorkItemRetentionDays", "30"),
            ("Worker", "ThumbnailShortEdge", "300"),
            ("Worker", "ThumbnailJpegQuality", "75"),
            ("Worker", "PreviewLongEdge", "1920"),
            ("Worker", "PreviewJpegQuality", "85"),
            ("Worker", "BlurhashSampleLongEdge", "64"),
            ("Worker", "FfmpegPath", "ffmpeg"),
            ("Worker", "FfprobePath", "ffprobe"),
            ("Worker", "VideoShortEdge", "720"),
            ("Worker", "VideoBitrateKbps", "2000"),
            ("Worker", "ProxyReserveGigabytes", "5"),
            ("Worker", "PictureMemoryGigabytes", "2"));
    }
}
