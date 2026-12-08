using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using System.Runtime.CompilerServices;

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

public sealed class EfWorkItemCanceller(AnichronDbContext db, IClock clock) : IWorkItemCanceller
{
    // Stryker disable all
    public async Task<CancelOutcome> CancelAsync(Guid id, CancellationToken ct)
        => await CancelWhereAsync("Id", id, ct) switch
        {
            [nameof(WorkItemStatus.Cancelled)] => CancelOutcome.Cancelled,
            [_] => CancelOutcome.Requested,
            _ => await db.WorkItems.AnyAsync(w => w.Id == id, ct) ? CancelOutcome.Finished : CancelOutcome.NotFound,
        };

    // Stryker disable all
    public async Task<int> CancelForConfigAsync(Guid storageConfigId, CancellationToken ct)
        => (await CancelWhereAsync("StorageConfigId", storageConfigId, ct))
            .Count(status => status == nameof(WorkItemStatus.Running));

    // Stryker disable all
    private Task<List<string>> CancelWhereAsync(string keyColumn, Guid key, CancellationToken ct)
        => db.Database.SqlQuery<string>(FormattableStringFactory.Create(
            $$"""
            UPDATE "WorkItems"
            SET "Status" = CASE WHEN "Status" = 'Queued' THEN 'Cancelled' ELSE "Status" END,
                "FinishedAt" = CASE WHEN "Status" = 'Queued' THEN {0} ELSE "FinishedAt" END,
                "CancelRequestedAt" = COALESCE("CancelRequestedAt", {0}),
                "UpdatedAt" = CASE WHEN "CancelRequestedAt" IS NULL THEN {0} ELSE "UpdatedAt" END
            WHERE "{{keyColumn}}" = {1} AND "Status" IN ('Queued', 'Running')
            RETURNING "Status" AS "Value"
            """,
            clock.GetCurrentInstant(), key)).ToListAsync(ct);
}
