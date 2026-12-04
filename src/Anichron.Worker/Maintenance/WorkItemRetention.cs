using Anichron.Core.Work;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Maintenance;

public sealed partial class WorkItemRetentionHandler(
    IWorkItemStore store,
    IWorkerPresenceStore presences,
    IClock clock,
    IOptions<WorkerSettings> options,
    ILogger<WorkItemRetentionHandler> logger) : IWorkHandler<WorkItemRetentionPayload, WorkItemRetentionResult>
{
    public async Task<WorkItemRetentionResult?> RunAsync(WorkItemRetentionPayload payload, WorkRun run, CancellationToken ct)
    {
        var cutoff = clock.GetCurrentInstant() - Duration.FromDays(options.Value.WorkItemRetentionDays);
        var deleted = await store.DeleteFinishedBeforeAsync(cutoff, ct);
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

public sealed class WorkItemRetentionSchedule(IOptions<WorkerSettings> options)
    : WorkSchedule<WorkItemRetentionPayload>(
        new WorkItemRetentionPayload(), Duration.FromHours(options.Value.WorkItemRetentionIntervalHours));
