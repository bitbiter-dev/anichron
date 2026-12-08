using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace Anichron.Core.Work;

public sealed record WorkItemView(
    Guid Id,
    WorkKind Kind,
    Guid? StorageConfigId,
    Guid? RequestedBy,
    string? RequestedByName,
    string? OwnerName,
    Instant RequestedAt,
    WorkItemStatus Status,
    int Attempt,
    int Stalls,
    string? ClaimedBy,
    Instant? StartedAt,
    Instant? FinishedAt,
    Instant UpdatedAt,
    WorkProgress Progress,
    string? Result,
    string? Error,
    Instant? CancelRequestedAt);

/// <summary>The part of the list an item is in, by its status.</summary>
public enum WorkItemGroup
{
    /// <summary>Queued and running items.</summary>
    Active = 0,

    /// <summary>Succeeded, failed and cancelled items.</summary>
    Finished = 1,
}

public static class WorkItemGroups
{
    /// <summary>The statuses of the items in a group.</summary>
    /// <param name="group">The group.</param>
    public static IReadOnlyList<WorkItemStatus> Statuses(this WorkItemGroup group)
        => group switch
        {
            WorkItemGroup.Active => [WorkItemStatus.Queued, WorkItemStatus.Running],
            _ => [WorkItemStatus.Succeeded, WorkItemStatus.Failed, WorkItemStatus.Cancelled],
        };
}

/// <summary>Which items a page of the list holds.</summary>
/// <param name="Group">The group the page belongs to.</param>
/// <param name="After">The previous page's last item, or <c>null</c> for the group's first page.</param>
/// <param name="Size">The most items on the page, running items on the first active page aside.</param>
public sealed record WorkItemQuery(WorkItemGroup Group, KeysetCursor? After, int Size);

public sealed record WorkItemCounts(int Active, int Finished);

public interface IWorkItemReader
{
    /// <summary>
    /// A page of one group. Active: every running item on the first page, then queued items, each oldest request
    /// first. Finished: latest finish first. Ties go by id.
    /// </summary>
    /// <param name="query">The group and the page.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The page, and the cursor of the next one.</returns>
    Task<KeysetPage<WorkItemView>> ListAsync(WorkItemQuery query, CancellationToken ct);

    Task<WorkItemCounts> CountsAsync(CancellationToken ct);

    Task<WorkItemView?> FindAsync(Guid id, CancellationToken ct);

    /// <summary>Every item that changed after a point in time, oldest change first.</summary>
    /// <param name="since">Only items whose <see cref="WorkItem.UpdatedAt"/> is later are returned.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The changed items, ordered by <see cref="WorkItem.UpdatedAt"/> and then id.</returns>
    Task<IReadOnlyList<WorkItemView>> UpdatedSinceAsync(Instant since, CancellationToken ct);

    /// <summary>The newest <see cref="WorkItem.UpdatedAt"/> of any item.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The newest change time, or null when there are no items.</returns>
    Task<Instant?> LatestUpdateAsync(CancellationToken ct);

    /// <summary>The running item each claimant holds under a lease, its latest start when it holds several.</summary>
    /// <param name="now">The instant a lease is compared with.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The item by its claimant's name.</returns>
    Task<IReadOnlyDictionary<string, WorkItemView>> CurrentByClaimantAsync(Instant now, CancellationToken ct);

    /// <summary>The running item of each of the storage configs that has one.</summary>
    /// <param name="storageConfigIds">The configs asked about.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The running item's id by its config.</returns>
    Task<IReadOnlyDictionary<Guid, Guid>> RunningByConfigAsync(IReadOnlyCollection<Guid> storageConfigIds, CancellationToken ct);

    /// <summary>What the queue holds for each schedule key, in one query.</summary>
    /// <param name="keys">The schedule keys asked about.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Every key asked about; <see cref="ScheduleRun.Never"/> for one no item carries.</returns>
    Task<IReadOnlyDictionary<string, ScheduleRun>> ScheduleRunsAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
}

public sealed class EfWorkItemReader(AnichronDbContext db) : IWorkItemReader
{
    public Task<KeysetPage<WorkItemView>> ListAsync(WorkItemQuery query, CancellationToken ct)
        => query.Group == WorkItemGroup.Active
            ? ActiveAsync(query, ct)
            : KeysetPage.ReadAsync<WorkItemView>(
                query.Size,
                async take => await FinishedQuery(db, query.After, take).ToListAsync(ct),
                view => new KeysetCursor(view.FinishedAt!.Value, view.Id));

    public async Task<WorkItemCounts> CountsAsync(CancellationToken ct)
        => new(
            await GroupQuery(db, WorkItemGroup.Active).CountAsync(ct),
            await GroupQuery(db, WorkItemGroup.Finished).CountAsync(ct));

    public Task<WorkItemView?> FindAsync(Guid id, CancellationToken ct)
        => db.WorkItems.Where(w => w.Id == id).Select(ToView(db)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WorkItemView>> UpdatedSinceAsync(Instant since, CancellationToken ct)
        => await UpdatedSinceQuery(db, since).ToListAsync(ct);

    public Task<Instant?> LatestUpdateAsync(CancellationToken ct)
        => db.WorkItems.MaxAsync(w => (Instant?)w.UpdatedAt, ct);

    public async Task<IReadOnlyDictionary<string, WorkItemView>> CurrentByClaimantAsync(Instant now, CancellationToken ct)
        => (await CurrentQuery(db, now).ToListAsync(ct))
            .DistinctBy(view => view.ClaimedBy)
            .ToDictionary(view => view.ClaimedBy!);

    public async Task<IReadOnlyDictionary<Guid, Guid>> RunningByConfigAsync(
        IReadOnlyCollection<Guid> storageConfigIds, CancellationToken ct)
        => await RunningByConfigQuery(db, storageConfigIds)
            .ToDictionaryAsync(item => item.StorageConfigId!.Value, item => item.Id, ct);

    internal static IQueryable<WorkItem> RunningByConfigQuery(AnichronDbContext db, IReadOnlyCollection<Guid> storageConfigIds)
        => db.WorkItems.Where(w =>
            w.Status == WorkItemStatus.Running
            && w.StorageConfigId != null
            && storageConfigIds.Contains(w.StorageConfigId.Value));

    public async Task<IReadOnlyDictionary<string, ScheduleRun>> ScheduleRunsAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var found = await ScheduleRunsQuery(db, keys).ToDictionaryAsync(r => r.Key, r => r.Run, ct);
        return keys.Distinct().ToDictionary(key => key, key => found.GetValueOrDefault(key, ScheduleRun.Never));
    }

    internal static IQueryable<KeyedRun> ScheduleRunsQuery(AnichronDbContext db, IReadOnlyCollection<string> keys)
    {
        var active = WorkItemGroup.Active.Statuses();
        return db.WorkItems
            .Where(w => keys.Contains(w.DedupKey!))
            .GroupBy(w => w.DedupKey!)
            .Select(g => new KeyedRun(
                g.Key,
                new ScheduleRun(
                    g.Max(w => w.FinishedAt),
                    g.Where(w => active.Contains(w.Status))
                        .OrderBy(w => w.Status == WorkItemStatus.Running ? 0 : 1)
                        .ThenBy(w => w.RequestedAt)
                        .Select(w => (Guid?)w.Id)
                        .FirstOrDefault())));
    }

    internal sealed record KeyedRun(string Key, ScheduleRun Run);

    internal static IQueryable<WorkItemView> CurrentQuery(AnichronDbContext db, Instant now)
        => db.WorkItems
            .Where(w => w.Status == WorkItemStatus.Running && w.ClaimedBy != null && w.LeaseUntil > now)
            .OrderByDescending(w => w.StartedAt)
            .ThenByDescending(w => w.Id)
            .Select(ToView(db));

    internal static IQueryable<WorkItem> GroupQuery(AnichronDbContext db, WorkItemGroup group)
    {
        var statuses = group.Statuses();
        return db.WorkItems.Where(w => statuses.Contains(w.Status));
    }

    internal static IQueryable<WorkItemView> RunningQuery(AnichronDbContext db)
        => db.WorkItems
            .Where(w => w.Status == WorkItemStatus.Running)
            .OrderBy(w => w.RequestedAt)
            .ThenBy(w => w.Id)
            .Select(ToView(db));

    internal static IQueryable<WorkItemView> QueuedQuery(AnichronDbContext db, KeysetCursor? after, int take)
        => db.WorkItems
            .Where(w => w.Status == WorkItemStatus.Queued)
            .PageOldestFirst(after, w => w.RequestedAt, w => w.Id, take)
            .Select(ToView(db));

    internal static IQueryable<WorkItemView> FinishedQuery(AnichronDbContext db, KeysetCursor? after, int take)
        => GroupQuery(db, WorkItemGroup.Finished)
            .Page(after, w => w.FinishedAt!.Value, w => w.Id, take)
            .Select(ToView(db));

    private async Task<KeysetPage<WorkItemView>> ActiveAsync(WorkItemQuery query, CancellationToken ct)
    {
        IReadOnlyList<WorkItemView> running = query.After is null ? await RunningQuery(db).ToListAsync(ct) : [];
        var queued = await KeysetPage.ReadAsync<WorkItemView>(
            query.Size,
            async take => await QueuedQuery(db, query.After, take).ToListAsync(ct),
            view => new KeysetCursor(view.RequestedAt, view.Id));
        return queued with { Items = [.. running, .. queued.Items] };
    }

    internal static IQueryable<WorkItemView> UpdatedSinceQuery(AnichronDbContext db, Instant since)
        => db.WorkItems
            .Where(w => w.UpdatedAt > since)
            .OrderBy(w => w.UpdatedAt)
            .ThenBy(w => w.Id)
            .Select(ToView(db));

    private static Expression<Func<WorkItem, WorkItemView>> ToView(AnichronDbContext db)
        => w => new WorkItemView(
            w.Id, w.Kind, w.StorageConfigId, w.RequestedBy,
            db.Users.Where(u => u.Id == w.RequestedBy).Select(u => u.Username).FirstOrDefault(),
            db.StorageConfigs.Where(c => c.Id == w.StorageConfigId).Select(c => c.User.Username).FirstOrDefault(),
            w.RequestedAt, w.Status, w.Attempt, w.Stalls,
            w.ClaimedBy, w.StartedAt, w.FinishedAt, w.UpdatedAt,
            new WorkProgress(w.ProgressDone, w.ProgressTotal), w.Result, w.Error,
            w.CancelRequestedAt);
}
