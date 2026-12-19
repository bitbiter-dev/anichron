using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public enum CancelOutcome
{
    /// <summary>The item was queued and is now cancelled; it never starts.</summary>
    Cancelled = 1,

    /// <summary>The item is running; its Worker cancels the handler at the next heartbeat.</summary>
    Requested = 2,

    Finished = 3,
    NotFound = 4,
}

public interface IWorkItemCanceller
{
    Task<CancelOutcome> CancelAsync(Guid id, CancellationToken ct);

    /// <summary>Cancels every queued item of a storage config, and asks its running item to cancel.</summary>
    /// <param name="storageConfigId">The config whose items are cancelled.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>How many of its items are still running.</returns>
    Task<int> CancelForConfigAsync(Guid storageConfigId, CancellationToken ct);
}

/// <summary>What a cancel's update answered, read as outcomes.</summary>
public static class CancelStatuses
{
    /// <summary>The outcome of cancelling one item, or null when no queued or running item matched.</summary>
    /// <param name="statuses">The statuses the update left the matched items in.</param>
    public static CancelOutcome? Of(IReadOnlyList<string> statuses)
        => statuses switch
        {
            [nameof(WorkItemStatus.Cancelled)] => CancelOutcome.Cancelled,
            [_] => CancelOutcome.Requested,
            _ => null,
        };

    /// <summary>How many matched items still run, asked to cancel.</summary>
    /// <param name="statuses">The statuses the update left the matched items in.</param>
    public static int Running(IReadOnlyList<string> statuses)
        => statuses.Count(status => status == nameof(WorkItemStatus.Running));
}

public sealed class EfWorkItemCanceller(AnichronDbContext db, IClock clock) : IWorkItemCanceller
{
    // Stryker disable all
    public async Task<CancelOutcome> CancelAsync(Guid id, CancellationToken ct)
        => CancelStatuses.Of(await CancelWhereAsync(id, null, ct))
            ?? (await db.WorkItems.AnyAsync(w => w.Id == id, ct) ? CancelOutcome.Finished : CancelOutcome.NotFound);

    // Stryker disable all
    public async Task<int> CancelForConfigAsync(Guid storageConfigId, CancellationToken ct)
        => CancelStatuses.Running(await CancelWhereAsync(null, storageConfigId, ct));

    // Stryker disable all
    private Task<List<string>> CancelWhereAsync(Guid? id, Guid? storageConfigId, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        const string queued = nameof(WorkItemStatus.Queued);
        const string running = nameof(WorkItemStatus.Running);
        const string cancelled = nameof(WorkItemStatus.Cancelled);
        return db.Database.SqlQuery<string>($"""
            UPDATE "WorkItems"
            SET "Status" = CASE WHEN "Status" = {queued} THEN {cancelled} ELSE "Status" END,
                "FinishedAt" = CASE WHEN "Status" = {queued} THEN {now} ELSE "FinishedAt" END,
                "CancelRequestedAt" = COALESCE("CancelRequestedAt", {now}),
                "UpdatedAt" = CASE WHEN "CancelRequestedAt" IS NULL THEN {now} ELSE "UpdatedAt" END
            WHERE ({id}::uuid IS NULL OR "Id" = {id})
              AND ({storageConfigId}::uuid IS NULL OR "StorageConfigId" = {storageConfigId})
              AND "Status" IN ({queued}, {running})
            RETURNING "Status" AS "Value"
            """).ToListAsync(ct);
    }
}
