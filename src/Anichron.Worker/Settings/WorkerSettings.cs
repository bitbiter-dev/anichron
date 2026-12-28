using Anichron.Infrastructure.Configuration;
using System.ComponentModel.DataAnnotations;

namespace Anichron.Worker.Settings;

public sealed record WorkerSettings : IValidatableObject
{
    private const double bytesPerGigabyte = 1_000_000_000;

    // Stryker disable once String
    public string User { get; init; } = string.Empty;

    // Stryker disable once String
    public string RootPath { get; init; } = string.Empty;

    public string ExcludedDirectories { get; init; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int MaxConcurrentFiles { get; init; } = 4;

    /// <summary>The longest a crawl waits before it tries a file that keeps failing again.</summary>
    [Range(0.0, 3650.0, MinimumIsExclusive = true)]
    public double IngestionRetryMaxDays { get; init; } = 7;

    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double WorkPollIntervalSeconds { get; init; } = 5;

    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double WorkHeartbeatSeconds { get; init; } = 2;

    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double WorkLeaseSeconds { get; init; } = 60;

    /// <summary>How long a cancelled item may keep running before its Worker gives it up and exits.</summary>
    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double WorkCancelGraceSeconds { get; init; } = 20;

    [Range(1, int.MaxValue)]
    public int WorkMaxStalls { get; init; } = 3;

    /// <summary>How long a finished work item, and a Worker no longer running, is kept.</summary>
    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double WorkItemRetentionDays { get; init; } = 30;

    [Range(1, int.MaxValue)]
    public int BurstGapSeconds { get; init; } = 120;

    [Range(1, int.MaxValue)]
    public int BurstSpanSeconds { get; init; } = 300;

    [Range(0.0, 1.0, MinimumIsExclusive = true)]
    public double BurstSimilarityThreshold { get; init; } = 0.25;

    [Range(1, int.MaxValue)]
    public int ThumbnailShortEdge { get; init; } = 300;

    [Range(1, 100)]
    public int ThumbnailJpegQuality { get; init; } = 75;

    [Range(1, int.MaxValue)]
    public int PreviewLongEdge { get; init; } = 1920;

    [Range(1, 100)]
    public int PreviewJpegQuality { get; init; } = 85;

    /// <summary>
    /// The long edge of a compact preview. A change sizes only compact previews made afterwards, as
    /// <see cref="VideoShortEdge"/>.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int CompactPreviewLongEdge { get; init; } = 1280;

    [Range(0, 100)]
    public int CompactPreviewQuality { get; init; } = 85;

    [Range(3, 9)]
    public int CompactPreviewEffort { get; init; } = 7;

    [Range(1, int.MaxValue)]
    public int CompactPreviewChunkSize { get; init; } = 200;

    [Range(1, int.MaxValue)]
    public int BlurhashSampleLongEdge { get; init; } = 64;

    [Required]
    public string FfmpegPath { get; init; } = "ffmpeg";

    [Required]
    public string FfprobePath { get; init; } = "ffprobe";

    /// <summary>
    /// The short edge of a video proxy. A change sizes only videos ingested afterwards; an existing proxy keeps its
    /// size until its file changes.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int VideoShortEdge { get; init; } = 720;

    [Range(1, int.MaxValue)]
    public int VideoBitrateKbps { get; init; } = 2000;

    /// <summary>The space, in gigabytes of 10^9 bytes, the Worker leaves free on the proxy disk.</summary>
    [Range(0.0, double.MaxValue)]
    public double ProxyReserveGigabytes { get; init; } = 5;

    /// <summary>
    /// The memory, in gigabytes of 10^9 bytes, this Worker's picture decodes share. It counts estimates of decoding, not
    /// the Worker's whole memory.
    /// </summary>
    [Range(0.0, double.MaxValue, MinimumIsExclusive = true)]
    public double PictureMemoryGigabytes { get; init; } = 2;

    public IReadOnlyList<string> ExcludedDirectoryNames()
        => ConfigurationList.Parse(ExcludedDirectories, static name => name);

    public long ProxyReserveBytes() => (long)(ProxyReserveGigabytes * bytesPerGigabyte);

    public long PictureMemoryBytes() => (long)(PictureMemoryGigabytes * bytesPerGigabyte);

    /// <summary>How long after its last heartbeat that reached the database, or its claim, a running item stops itself.</summary>
    public TimeSpan SelfStopAfter() => TimeSpan.FromSeconds(WorkLeaseSeconds) / 2;

    /// <summary>
    /// How long after giving up an item its lease can be recovered at the earliest: the self-stop point less the cancel
    /// grace.
    /// </summary>
    public TimeSpan GiveUpMargin() => SelfStopAfter() - TimeSpan.FromSeconds(WorkCancelGraceSeconds);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var failures = ExcludedDirectoryNames()
            .Where(name => name.IndexOfAny(['/', '\\']) >= 0)
            .Select(name => new ValidationResult(
                $"Worker:ExcludedDirectories takes folder names, not paths: '{name}'.",
                [nameof(ExcludedDirectories)]))
            .ToList();
        if (SelfStopAfter() <= TimeSpan.FromSeconds(2 * WorkHeartbeatSeconds))
        {
            failures.Add(new ValidationResult(
                "Worker:WorkLeaseSeconds must be longer than four times Worker:WorkHeartbeatSeconds: a running item stops itself half a lease after its last heartbeat that reached the database, and a slow heartbeat may answer up to two intervals after the one before.",
                [nameof(WorkLeaseSeconds)]));
        }

        if (WorkLeaseSeconds <= 2 * WorkPollIntervalSeconds)
        {
            failures.Add(new ValidationResult(
                "Worker:WorkLeaseSeconds must be longer than twice Worker:WorkPollIntervalSeconds: a Worker counts as running for a lease after its last beat, and beats once a poll, so one late beat must not show it as stopped.",
                [nameof(WorkLeaseSeconds)]));
        }

        if (GiveUpMargin() <= TimeSpan.Zero)
        {
            failures.Add(new ValidationResult(
                "Worker:WorkCancelGraceSeconds must be shorter than half of Worker:WorkLeaseSeconds: a running item stops itself half a lease after its last heartbeat that reached the database, and its Worker must give it up within the lease, before another Worker may recover it.",
                [nameof(WorkCancelGraceSeconds)]));
        }

        if (BurstSpanSeconds < BurstGapSeconds)
        {
            failures.Add(new ValidationResult(
                "Worker:BurstSpanSeconds must be at least Worker:BurstGapSeconds, or no neighbour further away than the span can ever join.",
                [nameof(BurstSpanSeconds)]));
        }

        return failures;
    }
}
