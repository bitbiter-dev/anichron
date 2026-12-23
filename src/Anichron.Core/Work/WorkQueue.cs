using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Anichron.Core.Work;

/// <summary>The result of an enqueue: the item's id and whether a new item was created.</summary>
/// <param name="Id">The queued item's id.</param>
/// <param name="Created">True when a new item was inserted; false when it coalesced into an existing one.</param>
public record Enqueued(Guid Id, bool Created);

public interface IWorkQueue
{
    /// <summary>
    /// Adds a queued item, or returns the id of the queued item that already holds the payload's
    /// dedup key. Saves at once, so call it on a context with no other pending changes. Work for a
    /// storage config or a requester is inserted in a transaction of its own, so never call it inside one.
    /// Work for a config is refused when the config is disabled or gone; work without a config is never refused.
    /// </summary>
    /// <typeparam name="TPayload">The payload type, which names the kind.</typeparam>
    /// <param name="payload">What the handler receives.</param>
    /// <param name="requestedBy">The requesting user, or null when scheduled.</param>
    /// <param name="ct">Cancels the enqueue.</param>
    /// <returns>The queued item's id and whether it was newly created, or null when refused.</returns>
    Task<Enqueued?> EnqueueAsync<TPayload>(TPayload payload, Guid? requestedBy, CancellationToken ct)
        where TPayload : IWorkPayload;
}

public sealed class EfWorkQueue(AnichronDbContext db, IClock clock, IGuidFactory guids) : IWorkQueue
{
    internal const int MaxInsertAttempts = 3;

    public async Task<Enqueued?> EnqueueAsync<TPayload>(TPayload payload, Guid? requestedBy, CancellationToken ct)
        where TPayload : IWorkPayload
    {
        var dedupKey = payload.DedupKey;
        for (var attempt = 1; attempt <= MaxInsertAttempts; attempt++)
        {
            if (dedupKey is not null)
            {
                var waiting = await db.WorkItems
                    .Where(w => w.DedupKey == dedupKey && w.Status == WorkItemStatus.Queued)
                    .Select(w => (Guid?)w.Id)
                    .FirstOrDefaultAsync(ct);
                if (waiting is { } id)
                    return new Enqueued(id, Created: false);
            }

            var item = NewItem(payload, requestedBy, guids.NewGuid(), clock.GetCurrentInstant());
            var insert = await TryInsertAsync(item, ct);
            if (insert.Settled)
                return insert.Enqueued;
        }

        throw new InvalidOperationException(
            $"Enqueueing work with dedup key '{dedupKey}' lost the insert race {MaxInsertAttempts} times.");
    }

    internal static WorkItem NewItem<TPayload>(TPayload payload, Guid? requestedBy, Guid id, Instant now)
        where TPayload : IWorkPayload
        => new()
        {
            Id = id,
            Kind = TPayload.Kind,
            Payload = WorkJson.Serialize(payload),
            DedupKey = payload.DedupKey,
            StorageConfigId = payload.StorageConfigId,
            RequestedBy = requestedBy,
            RequestedAt = now,
            Status = WorkItemStatus.Queued,
            UpdatedAt = now,
        };

    private readonly record struct Insert(bool Settled, Enqueued? Enqueued);

    // Stryker disable all
    private async Task<Insert> TryInsertAsync(WorkItem item, CancellationToken ct)
    {
        if (item.StorageConfigId is null && item.RequestedBy is null)
            return await TrySaveAsync(item, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (item.RequestedBy is { } userId)
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR KEY SHARE
                """, ct);
        }

        if (item.StorageConfigId is not { } configId)
            return await SaveAndCommitAsync(item, tx, ct);

        var enabled = await db.Database.SqlQuery<bool>($"""
            SELECT NOT "IsDisabled" AS "Value" FROM "StorageConfigs" WHERE "Id" = {configId} FOR SHARE
            """).ToListAsync(ct);
        if (enabled is not [true])
            return new Insert(Settled: true, Enqueued: null);

        return await SaveAndCommitAsync(item, tx, ct);
    }

    // Stryker disable all
    private async Task<Insert> SaveAndCommitAsync(WorkItem item, IDbContextTransaction tx, CancellationToken ct)
    {
        var insert = await TrySaveAsync(item, ct);
        if (insert.Settled)
            await tx.CommitAsync(ct);
        return insert;
    }

    // Stryker disable all
    private async Task<Insert> TrySaveAsync(WorkItem item, CancellationToken ct)
    {
        db.WorkItems.Add(item);
        try
        {
            await db.SaveChangesAsync(ct);
            return new Insert(Settled: true, new Enqueued(item.Id, Created: true));
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(WorkItemIndexNames.QueuedDedupKeyUnique))
        {
            db.Entry(item).State = EntityState.Detached;
            return new Insert(Settled: false, Enqueued: null);
        }
    }
}
