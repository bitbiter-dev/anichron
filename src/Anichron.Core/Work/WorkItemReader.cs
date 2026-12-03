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

/// <summary>Which items a page of the list holds.</summary>
/// <param name="Status">Only items with this status, when set.</param>
/// <param name="Kind">Only items of this kind, when set.</param>
/// <param name="After">The previous page's last item, or <c>null</c> for the first page.</param>
/// <param name="Size">The most items on the page.</param>
public sealed record WorkItemQuery(WorkItemStatus? Status, WorkKind? Kind, KeysetCursor? After, int Size);

public interface IWorkItemReader
{
    /// <summary>A page of items, newest request first, then by id descending.</summary>
    /// <param name="query">The optional status and kind filters, and the page.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The page, and the cursor of the next one.</returns>
    Task<KeysetPage<WorkItemView>> ListAsync(WorkItemQuery query, CancellationToken ct);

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
}

public sealed class EfWorkItemReader(AnichronDbContext db) : IWorkItemReader
{
    public Task<KeysetPage<WorkItemView>> ListAsync(WorkItemQuery query, CancellationToken ct)
        => KeysetPage.ReadAsync<WorkItemView>(
            query.Size,
            async take => await ListQuery(db, query, take).ToListAsync(ct),
            view => new KeysetCursor(view.RequestedAt, view.Id));

    public Task<WorkItemView?> FindAsync(Guid id, CancellationToken ct)
        => db.WorkItems.Where(w => w.Id == id).Select(ToView(db)).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WorkItemView>> UpdatedSinceAsync(Instant since, CancellationToken ct)
        => await UpdatedSinceQuery(db, since).ToListAsync(ct);

    public Task<Instant?> LatestUpdateAsync(CancellationToken ct)
        => db.WorkItems.MaxAsync(w => (Instant?)w.UpdatedAt, ct);

    internal static IQueryable<WorkItemView> ListQuery(AnichronDbContext db, WorkItemQuery query, int take)
    {
        var matching = db.WorkItems.AsQueryable();
        if (query.Status is { } status)
            matching = matching.Where(w => w.Status == status);
        if (query.Kind is { } kind)
            matching = matching.Where(w => w.Kind == kind);
        if (query.After is { } cursor)
        {
            matching = matching.Where(w => w.RequestedAt < cursor.At
                || (w.RequestedAt == cursor.At && w.Id.CompareTo(cursor.Id) < 0));
        }

        return matching
            .OrderByDescending(w => w.RequestedAt)
            .ThenByDescending(w => w.Id)
            .Take(take)
            .Select(ToView(db));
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
