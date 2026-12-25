using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Work;

namespace Anichron.Worker.Crawling;

internal sealed partial class CrawlHandler(
    EnabledStorageConfigs activeConfigs,
    IUserStorageConfigRepository configs,
    IFileIngestionPipeline pipeline,
    IMissingFileSweep sweep,
    IIngestionFailureLedger ledger,
    ISharedContentReporter reporter,
    IWorkQueue queue,
    ProxyDisk disk,
    ILogger<CrawlHandler> logger) : IWorkHandler<CrawlPayload, CrawlResult>
{
    public async Task<CrawlResult?> RunAsync(CrawlPayload payload, WorkRun run, CancellationToken ct)
    {
        if (await activeConfigs.FindAsync(CrawlPayload.Kind, payload.StorageConfigId, ct) is not { } config)
            return null;

        Log.Crawling(logger, config.RootPath, config.UserId);
        var failing = await ledger.LoadAsync(config, ct);
        var crawl = await pipeline.RunAsync(config, failing, run.Progress, ct);
        if (crawl.Result.WaitingForSpace > 0)
        {
            var space = disk.Measure();
            Log.WaitingForSpace(logger, crawl.Result.WaitingForSpace, config.Id, space.FreeBytes, space.ReserveBytes);
        }

        var missing = await sweep.SweepAsync(config, crawl, ct);
        var reconciliation = Reconcile(config, crawl, missing);
        await ledger.RecordAsync(config, crawl, missing, ct);
        var result = crawl.Result with
        {
            Duplicates = await ReportDuplicatesAsync(config, crawl.DuplicateCopies, ct),
            Reconciliation = reconciliation,
        };
        await queue.EnqueueAsync(new BurstDetectionPayload(config.Id), null, ct);
        if (result.Ingested > 0)
            await queue.EnqueueAsync(CompactPreviewPayload.For(config.Id), null, ct);
        return result;
    }

    private ReconciliationCounts Reconcile(UserStorageConfig config, CrawlRun run, MissingFiles missing)
    {
        var counts = new ReconciliationCounts(run.SoftDeleted + missing.SoftDeleted, run.AutoRestored, missing.SkippedBecause);
        if (counts.SkippedBecause is { } reason)
            Log.ReconciledWithoutSweep(logger, config.Id, counts.SoftDeleted, counts.AutoRestored, reason);
        else
            Log.Reconciled(logger, config.Id, counts.SoftDeleted, counts.AutoRestored);
        return counts;
    }

    private async Task<DuplicateCounts?> ReportDuplicatesAsync(
        UserStorageConfig config, int copiesWithin, CancellationToken ct)
    {
        try
        {
            var usersConfigs = await configs.GetEnabledByUserIdAsync(config.UserId, ct);
            return await reporter.ReportAsync(config, usersConfigs, copiesWithin, ct);
        }
        catch (Exception ex) when (!IngestionCancellation.IsRequested(ex, ct))
        {
            Log.DuplicateReportFailed(logger, config.Id, ex);
            return null;
        }
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Crawling {RootPath} (userId={UserId}).")]
        public static partial void Crawling(ILogger logger, string rootPath, Guid userId);

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Reconciled storage config {Id}: {SoftDeleted} soft-deleted, {AutoRestored} auto-restored.")]
        public static partial void Reconciled(ILogger logger, Guid id, int softDeleted, int autoRestored);

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Reconciled storage config {Id}: {SoftDeleted} soft-deleted, {AutoRestored} auto-restored; "
                + "missing files were not looked for ({Reason}).")]
        public static partial void ReconciledWithoutSweep(ILogger logger, Guid id, int softDeleted, int autoRestored, MissingFileSkip reason);

        [LoggerMessage(
            Level = LogLevel.Warning,
            Message = "{Waiting} files of storage config {Id} wait for the next crawl: their proxies don't fit on the proxy disk above "
                + "the reserve ({FreeBytes} bytes free, {ReserveBytes} kept in reserve).")]
        public static partial void WaitingForSpace(ILogger logger, long waiting, Guid id, long freeBytes, long reserveBytes);

        [LoggerMessage(Level = LogLevel.Error, Message = "Reporting duplicate content for storage config {Id} failed.")]
        public static partial void DuplicateReportFailed(ILogger logger, Guid id, Exception ex);
    }
}
