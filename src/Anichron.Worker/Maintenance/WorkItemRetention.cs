using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Maintenance;

public sealed partial class WorkItemRetentionHandler(
    IWorkItemStore store,
    IWorkerPresenceStore presences,
    IWorkScheduleIntervalReader intervalReader,
    IClock clock,
    IOptions<WorkerSettings> options,
    ILogger<WorkItemRetentionHandler> logger) : IWorkHandler<WorkItemRetentionPayload, WorkItemRetentionResult>
{
    public async Task<WorkItemRetentionResult?> RunAsync(WorkItemRetentionPayload payload, WorkRun run, CancellationToken ct)
    {
        var cutoff = clock.GetCurrentInstant() - Duration.FromDays(options.Value.WorkItemRetentionDays);
        WorkKind[] periodicKinds = [.. (await intervalReader.ReadAsync(ct)).Keys];
        var deleted = await store.DeleteFinishedBeforeAsync(cutoff, periodicKinds, ct);
        var forgotten = await presences.DeleteExpiredBeforeAsync(cutoff, ct);
        Log.Deleted(logger, deleted, forgotten);
        return new WorkItemRetentionResult(deleted, cutoff, forgotten);
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} finished work item(s) and {Workers} Worker(s) stopped past retention.")]
        public static partial void Deleted(ILogger logger, int count, int workers);
    }
}
