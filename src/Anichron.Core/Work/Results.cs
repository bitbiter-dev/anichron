using System.Text.Json.Serialization;

namespace Anichron.Core.Work;

/// <summary>What a work item did, as its kind's handler returns it and its result stores it.</summary>
public abstract record WorkResult
{
    private protected WorkResult()
    {
    }
}

public sealed record TokenCleanupResult(int Deleted) : WorkResult;

/// <summary>What a retention run deleted.</summary>
/// <param name="Deleted">Finished items deleted.</param>
/// <param name="FinishedBefore">The cutoff: items finished before it were deleted.</param>
/// <param name="WorkersForgotten">Workers deleted because they stopped running before the cutoff.</param>
public sealed record WorkItemRetentionResult(int Deleted, Instant FinishedBefore, int WorkersForgotten) : WorkResult;

/// <summary>A crawl's results summary. A Live Photo pair counts as one item.</summary>
/// <param name="Found">Items the walk queued for ingestion.</param>
/// <param name="Processed">Items handled without an error, unchanged ones included.</param>
/// <param name="Failed">Items whose ingestion failed.</param>
public sealed record CrawlResult(long Found, long Processed, long Failed) : WorkResult
{
    /// <summary>Processed items whose content was read: new, edited, or restored with changed content.</summary>
    public long Ingested { get; init; }

    /// <summary>Files the walk reached and found no media type for; excluded folders and files are not counted.</summary>
    public int SkippedUnsupported { get; init; }

    /// <summary>The duplicate report for the crawled config, or null when the report failed.</summary>
    public DuplicateCounts? Duplicates { get; init; }

    public ReconciliationCounts? Reconciliation { get; init; }

    /// <summary>Links the walk skipped, to files or folders: a crawl never follows a link.</summary>
    public int SkippedLinks { get; init; }

    /// <summary>Items the walk skipped because they keep failing and are not due again; not counted in found.</summary>
    public int SkippedFailing { get; init; }

    /// <summary>Found items neither processed nor failed: their proxies were not made, because the proxy disk is short of
    /// space.</summary>
    public long WaitingForSpace { get; init; }
}

/// <summary>Duplicate content found by one config's crawl.</summary>
/// <param name="CopiesWithin">Second copies of stored content at another path in the crawled config.</param>
/// <param name="PairsAcross">Pairs of the same content in the crawled config and another of the user's configs.</param>
public sealed record DuplicateCounts(int CopiesWithin, int PairsAcross);

/// <summary>How a crawl brought the config's rows in line with its files.</summary>
/// <param name="SoftDeleted">Rows soft-deleted, while ingesting or because the walk did not find their file.</param>
/// <param name="AutoRestored">Soft-deleted rows made active again because the crawl found their file.</param>
/// <param name="SkippedBecause">Why missing files were not looked for, or null when they were.</param>
public sealed record ReconciliationCounts(int SoftDeleted, int AutoRestored, MissingFileSkip? SkippedBecause);

/// <summary>Why a crawl soft-deleted nothing, though rows may be missing.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MissingFileSkip>))]
public enum MissingFileSkip
{
    /// <summary>The walk skipped a folder it could not read.</summary>
    IncompleteWalk = 0,

    /// <summary>The walk found no media files while the config has active rows, as when a storage is not mounted.</summary>
    EmptyRoot = 1,
}

public sealed record BurstDetectionResult : WorkResult
{
    public int Checked { get; init; }
    public int Created { get; init; }
    public int Merged { get; init; }
    public int Dissolved { get; init; }
    public int Matched { get; init; }
    public int NotMatched { get; init; }
}

public sealed record CompactPreviewResult : WorkResult
{
    public int Converted { get; init; }
    public int Failed { get; init; }
    public int Remaining { get; init; }

    /// <summary>Assets still without a compact preview when the item stopped, because the proxy disk is short of space;
    /// the next scheduled run makes them.</summary>
    public int WaitingForSpace { get; init; }
}

/// <summary>What a sweep reported.</summary>
/// <param name="Orphans">Files no proxy row references, last written more than the grace period before the scan.</param>
/// <param name="Bytes">Their size in all.</param>
/// <param name="TemporaryFiles">Orphans left by an unfinished proxy write.</param>
/// <param name="ConfigsGone">Storage configs named by orphans' directories that no longer exist.</param>
public sealed record ProxySweepResult(int Orphans, long Bytes, int TemporaryFiles, int ConfigsGone) : WorkResult;

public sealed record ProxyDeletionResult(int Deleted, int SkippedReferenced, int SkippedChanged, int Missing, int Failed) : WorkResult;

/// <summary>What a purge did.</summary>
/// <param name="Purged">Rows deleted.</param>
/// <param name="SkippedRestored">Rows kept because they were restored since the request.</param>
/// <param name="AlreadyGone">Rows no longer there, as on a retry.</param>
/// <param name="ProxyFilesDeleted">Proxy files of purged rows deleted, or found already gone.</param>
/// <param name="ProxyFilesKept">Proxy files kept because another row references them.</param>
/// <param name="ProxyFilesFailed">Proxy files that could not be deleted, left for the proxy sweep.</param>
public sealed record AssetPurgeResult(
    int Purged, int SkippedRestored, int AlreadyGone, int ProxyFilesDeleted, int ProxyFilesKept, int ProxyFilesFailed) : WorkResult;
