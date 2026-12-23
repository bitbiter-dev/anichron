using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Ingestion.Proxy;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.ProxySweeps;

internal static class ProxyDeletionTally
{
    public static ProxyDeletionResult None { get; } = new(0, 0, 0, 0, 0);

    extension(ProxyDeletionResult result)
    {
        public ProxyDeletionResult Counting(ProxyDeletionOutcome outcome) => outcome switch
        {
            ProxyDeletionOutcome.Deleted => result with { Deleted = result.Deleted + 1 },
            ProxyDeletionOutcome.SkippedReferenced => result with { SkippedReferenced = result.SkippedReferenced + 1 },
            ProxyDeletionOutcome.SkippedChanged => result with { SkippedChanged = result.SkippedChanged + 1 },
            ProxyDeletionOutcome.Missing => result with { Missing = result.Missing + 1 },
            ProxyDeletionOutcome.Failed => result with { Failed = result.Failed + 1 },
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Not a deletion outcome."),
        };
    }
}

internal sealed partial class ProxyDeletionHandler(
    IProxyOrphanStore store,
    IUnitOfWork unitOfWork,
    ProxyFileRemover remover,
    IFileSystem fileSystem,
    IClock clock,
    ILogger<ProxyDeletionHandler> logger) : IWorkHandler<ProxyDeletionPayload, ProxyDeletionResult>
{
    internal const int BatchSize = 500;

    public async Task<ProxyDeletionResult?> RunAsync(ProxyDeletionPayload payload, WorkRun run, CancellationToken ct)
    {
        var result = ProxyDeletionTally.None;
        var done = 0;
        while (await store.GetPendingAsync(payload, BatchSize, ct) is { Count: > 0 } batch)
        {
            foreach (var orphan in batch)
            {
                var outcome = await DeleteAsync(orphan, ct);
                orphan.DeletionOutcome = outcome;
                orphan.ProcessedAt = clock.GetCurrentInstant();
                await unitOfWork.SaveChangesAsync(ct);
                result = result.Counting(outcome);
                run.Progress.Report(++done);
            }

            store.DiscardTracked();
        }

        Log.Finished(logger, payload.SweepId, result.Deleted, result.SkippedReferenced, result.SkippedChanged, result.Missing, result.Failed);
        return result;
    }

    private async Task<ProxyDeletionOutcome> DeleteAsync(ProxyOrphan orphan, CancellationToken ct)
    {
        if (await store.IsReferencedAsync(orphan.ProxyPath, ct))
            return ProxyDeletionOutcome.SkippedReferenced;

        if (StoragePath.ResolveProxy(orphan.ProxyPath) is not { } file)
        {
            Log.OutsideRoot(logger, orphan.ProxyPath);
            return ProxyDeletionOutcome.Failed;
        }

        if (!fileSystem.File.Exists(file))
            return ProxyDeletionOutcome.Missing;
        if (ProxyFileStamp.Of(fileSystem.FileInfo.New(file)) != new ProxyFileStamp(orphan.SizeBytes, orphan.LastWriteTime))
            return ProxyDeletionOutcome.SkippedChanged;

        return remover.Delete(orphan.ProxyPath, file) ? ProxyDeletionOutcome.Deleted : ProxyDeletionOutcome.Failed;
    }

    private static partial class Log
    {
        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Deleted orphaned proxy files of sweep {SweepId}: {Deleted} deleted, {SkippedReferenced} referenced, "
                + "{SkippedChanged} changed, {Missing} missing, {Failed} failed.")]
        public static partial void Finished(
            ILogger logger, Guid sweepId, int deleted, int skippedReferenced, int skippedChanged, int missing, int failed);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Did not delete orphaned proxy file {ProxyPath}: it resolves outside the proxy root.")]
        public static partial void OutsideRoot(ILogger logger, string proxyPath);
    }
}
