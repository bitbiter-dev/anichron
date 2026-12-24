using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using Npgsql;

namespace Anichron.Worker.Work;

public sealed partial class EfWorkItemStore(IDbContextFactory<AnichronDbContext> contexts, ILogger<EfWorkItemStore> logger) : IWorkItemStore
{
    internal const string StalledError = "Stalled: the lease expired without a heartbeat too many times.";
    internal const string SupersededError = "Superseded by the queued item with the same dedup key.";

    private sealed record ClaimRow(Guid Id, string Kind, string Payload, int Attempt);

    private sealed record Scope(Guid? RequestedBy, Guid? StorageConfigId);

    private sealed record Recovery(Instant ExpiredBefore, int MaxStalls);

    // Stryker disable all
    public async Task<ClaimedWork?> ClaimAsync(
        string claimedBy, Guid? servedUserId, Instant now, Duration lease, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var leaseUntil = now + lease;
        var kinds = Enum.GetNames<WorkKind>();
        const string queued = nameof(WorkItemStatus.Queued);
        const string running = nameof(WorkItemStatus.Running);
        List<ClaimRow> rows;
        try
        {
            rows = await db.Database.SqlQuery<ClaimRow>($"""
                WITH claimable AS MATERIALIZED (
                    SELECT c."Id" FROM "StorageConfigs" c
                    WHERE (CAST({servedUserId} AS uuid) IS NULL OR c."UserId" = CAST({servedUserId} AS uuid))
                      AND EXISTS (
                        SELECT 1 FROM "WorkItems" w
                        WHERE w."StorageConfigId" = c."Id" AND w."Status" = {queued} AND w."Kind" = ANY({kinds}))
                    FOR SHARE SKIP LOCKED)
                UPDATE "WorkItems"
                SET "Status" = {running}, "Attempt" = "Attempt" + 1, "ClaimedBy" = {claimedBy},
                    "StartedAt" = {now}, "LeaseUntil" = {leaseUntil}, "UpdatedAt" = {now},
                    "ProgressDone" = 0, "ProgressTotal" = NULL
                WHERE "Id" = (
                    SELECT q."Id" FROM "WorkItems" q
                    WHERE q."Status" = {queued} AND q."Kind" = ANY({kinds})
                      AND (q."StorageConfigId" IS NULL
                        OR q."StorageConfigId" IN (SELECT "Id" FROM claimable))
                      AND NOT EXISTS (
                        SELECT 1 FROM "WorkItems" r
                        WHERE r."Status" = {running} AND r."StorageConfigId" = q."StorageConfigId")
                    ORDER BY q."RequestedAt", q."Id"
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING "Id", "Kind", "Payload", "Attempt"
                """).ToListAsync(ct);
        }
        catch (Exception ex) when (IsViolationOf(ex, WorkItemIndexNames.RunningStorageConfigUnique))
        {
            return null;
        }

        return rows is [var row]
            ? new ClaimedWork(new WorkAttempt(row.Id, row.Attempt), Enum.Parse<WorkKind>(row.Kind), row.Payload)
            : null;
    }

    // Stryker disable all
    public async Task<HeartbeatOutcome> HeartbeatAsync(
        WorkAttempt attempt, WorkProgress progress, Instant now, Duration lease, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var leaseUntil = now + lease;
        const string running = nameof(WorkItemStatus.Running);
        var cancelRequested = await db.Database.SqlQuery<bool>($"""
            UPDATE "WorkItems"
            SET "LeaseUntil" = {leaseUntil}, "ProgressDone" = {progress.Done},
                "ProgressTotal" = CAST({progress.Total} AS bigint),
                "UpdatedAt" = CASE
                    WHEN "ProgressDone" = {progress.Done}
                      AND "ProgressTotal" IS NOT DISTINCT FROM CAST({progress.Total} AS bigint)
                    THEN "UpdatedAt" ELSE {now} END
            WHERE "Id" = {attempt.Id} AND "Attempt" = {attempt.Attempt} AND "Status" = {running}
            RETURNING "CancelRequestedAt" IS NOT NULL AS "Value"
            """).ToListAsync(ct);
        return cancelRequested switch
        {
            [] => HeartbeatOutcome.Lost,
            [true] => HeartbeatOutcome.CancelRequested,
            _ => HeartbeatOutcome.Held,
        };
    }

    public Task SucceedAsync(
        WorkAttempt attempt, WorkProgress progress, string? result, Instant now, CancellationToken ct)
        => FinishAsync(attempt, WorkItemStatus.Succeeded, progress, result, error: null, now, ct);

    public Task FailAsync(
        WorkAttempt attempt, WorkProgress progress, string error, Instant now, CancellationToken ct)
        => FinishAsync(attempt, WorkItemStatus.Failed, progress, result: null, error, now, ct);

    public Task CancelAsync(
        WorkAttempt attempt, WorkProgress progress, string? result, Instant now, CancellationToken ct)
        => FinishAsync(attempt, WorkItemStatus.Cancelled, progress, result, error: null, now, ct);

    // Stryker disable all
    private async Task FinishAsync(
        WorkAttempt attempt,
        WorkItemStatus status,
        WorkProgress progress,
        string? result,
        string? error,
        Instant now,
        CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await Running(db, attempt).ExecuteUpdateAsync(s => s
            .SetProperty(w => w.Status, status)
            .SetProperty(w => w.ProgressDone, progress.Done)
            .SetProperty(w => w.ProgressTotal, progress.Total)
            .SetProperty(w => w.Result, result)
            .SetProperty(w => w.Error, error)
            .SetProperty(w => w.FinishedAt, now)
            .SetProperty(w => w.UpdatedAt, now), ct);
    }

    // Stryker disable all
    public async Task ReleaseAsync(WorkAttempt attempt, Instant now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await TryReturnToQueueAsync(db, attempt, recovery: null, now, ct))
        {
            throw new InvalidOperationException(
                $"Work item {attempt.Id} kept colliding with a queued item while returning to the queue.");
        }
    }

    // Stryker disable all
    public async Task RecoverExpiredLeasesAsync(Instant now, int maxStalls, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var expired = await Expired(db, now)
            .OrderBy(w => w.Id)
            .Select(w => new WorkAttempt(w.Id, w.Attempt))
            .ToListAsync(ct);
        foreach (var attempt in expired)
        {
            if (!await TryReturnToQueueAsync(db, attempt, new Recovery(now, maxStalls), now, ct))
                Log.NotRecovered(logger, attempt.Id);
        }
    }

    // Stryker disable all
    private static async Task<bool> TryReturnToQueueAsync(
        AnichronDbContext db, WorkAttempt attempt, Recovery? recovery, Instant now, CancellationToken ct)
    {
        var running = Running(db, attempt);
        if (recovery is { ExpiredBefore: var before })
            running = running.Where(w => w.LeaseUntil < before);

        for (var tries = 0; tries < 3; tries++)
        {
            if (await TryReturnToQueueOnceAsync(running, db, recovery, now, ct))
                return true;
        }

        return false;
    }

    // Stryker disable all
    private static async Task<bool> TryReturnToQueueOnceAsync(
        IQueryable<WorkItem> running, AnichronDbContext db, Recovery? recovery, Instant now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await running.Select(w => new Scope(w.RequestedBy, w.StorageConfigId)).ToListAsync(ct) is not [var scope])
            return true;

        await LockScopeAsync(db, scope, ct);
        var stall = recovery is null ? 0 : 1;
        try
        {
            if (recovery is { MaxStalls: var max } && await FailStalledAsync(running, max, now, ct) > 0)
            {
                await tx.CommitAsync(ct);
                return true;
            }

            var requeued = await running
                .Where(w => w.CancelRequestedAt == null && !db.WorkItems.Any(q =>
                    q.Status == WorkItemStatus.Queued && q.DedupKey != null && q.DedupKey == w.DedupKey))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(w => w.Status, WorkItemStatus.Queued)
                    .SetProperty(w => w.Stalls, w => w.Stalls + stall)
                    .SetProperty(w => w.ClaimedBy, (string?)null)
                    .SetProperty(w => w.StartedAt, (Instant?)null)
                    .SetProperty(w => w.LeaseUntil, (Instant?)null)
                    .SetProperty(w => w.UpdatedAt, now), ct);
            if (requeued == 0)
            {
                await running.ExecuteUpdateAsync(s => s
                    .SetProperty(w => w.Status, WorkItemStatus.Cancelled)
                    .SetProperty(w => w.Stalls, w => w.Stalls + stall)
                    .SetProperty(w => w.Error, w => w.CancelRequestedAt == null ? SupersededError : null)
                    .SetProperty(w => w.FinishedAt, now)
                    .SetProperty(w => w.UpdatedAt, now), ct);
            }

            await tx.CommitAsync(ct);
            return true;
        }
        catch (Exception ex) when (IsViolationOf(ex, WorkItemIndexNames.QueuedDedupKeyUnique))
        {
            return false;
        }
    }

    // Stryker disable all
    private static async Task LockScopeAsync(AnichronDbContext db, Scope scope, CancellationToken ct)
    {
        if (scope.RequestedBy is { } userId)
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR KEY SHARE
                """, ct);
        }

        if (scope.StorageConfigId is { } configId)
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM "StorageConfigs" WHERE "Id" = {configId} FOR SHARE
                """, ct);
        }
    }

    // Stryker disable all
    private static Task<int> FailStalledAsync(IQueryable<WorkItem> running, int maxStalls, Instant now, CancellationToken ct)
        => running.Where(w => w.Stalls + 1 >= maxStalls && w.CancelRequestedAt == null).ExecuteUpdateAsync(s => s
            .SetProperty(w => w.Status, WorkItemStatus.Failed)
            .SetProperty(w => w.Stalls, w => w.Stalls + 1)
            .SetProperty(w => w.Error, StalledError)
            .SetProperty(w => w.FinishedAt, now)
            .SetProperty(w => w.UpdatedAt, now), ct);

    // Stryker disable all
    private static bool IsViolationOf(Exception ex, string index)
        => (ex as PostgresException ?? ex.InnerException as PostgresException) is
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        } violation && violation.ConstraintName == index;

    // Stryker disable all
    public async Task<int> DeleteFinishedBeforeAsync(Instant cutoff, IReadOnlyCollection<WorkKind> periodicKinds, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var periodic = periodicKinds.Select(kind => kind.ToString()).ToArray();
        return await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "WorkItems"
            WHERE "Id" IN (
                SELECT w."Id" FROM "WorkItems" AS w
                WHERE w."FinishedAt" < {cutoff}
                  AND (w."DedupKey" IS NULL
                    OR NOT (w."Kind" = ANY({periodic}))
                    OR EXISTS (
                        SELECT 1 FROM "WorkItems" AS x
                        WHERE x."DedupKey" = w."DedupKey" AND x."FinishedAt" > w."FinishedAt"))
                FOR UPDATE OF w SKIP LOCKED)
            """, ct);
    }

    // Stryker disable all
    private static IQueryable<WorkItem> Running(AnichronDbContext db, WorkAttempt attempt)
        => db.WorkItems.Where(w =>
            w.Id == attempt.Id && w.Attempt == attempt.Attempt && w.Status == WorkItemStatus.Running);

    // Stryker disable all
    private static IQueryable<WorkItem> Expired(AnichronDbContext db, Instant now)
        => db.WorkItems.Where(w => w.Status == WorkItemStatus.Running && w.LeaseUntil < now);

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "Work item {Id} kept colliding with a queued item while its expired lease was recovered; the next tick tries again.")]
        public static partial void NotRecovered(ILogger logger, Guid id);
    }
}
