using Anichron.Infrastructure.Configuration;

namespace Anichron.Worker.Infrastructure;

internal static class WorkerIniDefaults
{
    internal static IReadOnlyList<IniEntry> Entries => [
        new IniEntry("Worker", "User", () => string.Empty),
        new IniEntry("Worker", "ExcludedDirectories", () => string.Empty),
        new IniEntry("Worker", "MaxConcurrentFiles", () => "4"),
        new IniEntry("Worker", "IngestionRetryMaxDays", () => "7"),
        new IniEntry("Worker", "WorkPollIntervalSeconds", () => "5"),
        new IniEntry("Worker", "WorkHeartbeatSeconds", () => "2"),
        new IniEntry("Worker", "WorkLeaseSeconds", () => "60"),
        new IniEntry("Worker", "WorkCancelGraceSeconds", () => "20"),
        new IniEntry("Worker", "WorkMaxStalls", () => "3"),
        new IniEntry("Worker", "WorkItemRetentionDays", () => "30"),
        new IniEntry("Worker", "ThumbnailShortEdge", () => "300"),
        new IniEntry("Worker", "ThumbnailJpegQuality", () => "75"),
        new IniEntry("Worker", "PreviewLongEdge", () => "1920"),
        new IniEntry("Worker", "PreviewJpegQuality", () => "85"),
        new IniEntry("Worker", "BlurhashSampleLongEdge", () => "64"),
        new IniEntry("Worker", "FfmpegPath", () => "ffmpeg"),
        new IniEntry("Worker", "FfprobePath", () => "ffprobe"),
        new IniEntry("Worker", "VideoShortEdge", () => "720"),
        new IniEntry("Worker", "VideoBitrateKbps", () => "2000"),
        new IniEntry("Worker", "ProxyReserveGigabytes", () => "5"),
        new IniEntry("Worker", "PictureMemoryGigabytes", () => "2"),
    ];
}
