using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public sealed record SoftDeletedAssetView(
    AssetMedia Media,
    int? Year,
    int? Month,
    int? Day,
    string FilePath,
    Instant LastSeenInStorage,
    SoftDeleteReason Reason)
{
    public Guid Id => Media.Id;
}

/// <summary>A page of soft-deleted assets.</summary>
/// <param name="Items">The page's assets, newest last seen first.</param>
/// <param name="Next">The cursor of the next page, or <c>null</c> on the last page.</param>
/// <param name="Total">The count of the whole list.</param>
public sealed record SoftDeletedPage(IReadOnlyList<SoftDeletedAssetView> Items, KeysetCursor? Next, int Total);

/// <summary>An asset accepted for a purge.</summary>
/// <param name="AssetId">The asset.</param>
/// <param name="StorageConfigId">Its storage config, which scopes the purge.</param>
public sealed record PurgeTarget(Guid AssetId, Guid StorageConfigId);

/// <summary>
/// Reads the caller's soft-deleted assets in enabled configs: a Live Photo's video is folded into its photo, and a video
/// whose photo is active is left out.
/// </summary>
public interface ISoftDeletedAssetReader
{
    /// <summary>One page, newest <see cref="MediaAsset.LastSeenInStorage"/> first, then by id descending, with the list's total.</summary>
    /// <param name="userId">The caller.</param>
    /// <param name="after">The last row of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="size">The most assets on the page.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<SoftDeletedPage> ReadPageAsync(Guid userId, KeysetCursor? after, int size, CancellationToken ct);

    /// <summary>Whether the list holds an asset that arrived after a time, or any asset when there is none.</summary>
    /// <param name="userId">The caller.</param>
    /// <param name="after">The caller's last visit of the list, or <c>null</c> when never visited.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<bool> AnyArrivedAsync(Guid userId, Instant? after, CancellationToken ct);

    /// <summary>
    /// The requested ids that the list holds, plus the soft-deleted video of each accepted Live Photo. Any other id is
    /// left out, whoever it belongs to.
    /// </summary>
    /// <param name="userId">The caller.</param>
    /// <param name="ids">The requested asset ids.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<IReadOnlyList<PurgeTarget>> ResolvePurgeAsync(Guid userId, IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public sealed class EfSoftDeletedAssetReader(AnichronDbContext db) : ISoftDeletedAssetReader
{
    public async Task<SoftDeletedPage> ReadPageAsync(Guid userId, KeysetCursor? after, int size, CancellationToken ct)
    {
        var page = await KeysetPage.ReadAsync<SoftDeletedAssetView>(
            size,
            async take => await Query(db, userId, after, take).ToListAsync(ct),
            view => new KeysetCursor(view.LastSeenInStorage, view.Id));
        var total = await Listed(db.MediaAssets.IgnoreQueryFilters(), userId).CountAsync(ct);
        return new SoftDeletedPage(page.Items, page.Next, total);
    }

    public Task<bool> AnyArrivedAsync(Guid userId, Instant? after, CancellationToken ct)
        => ArrivedQuery(db, userId, after).AnyAsync(ct);

    internal static IQueryable<MediaAsset> ArrivedQuery(AnichronDbContext db, Guid userId, Instant? after)
        => Listed(db.MediaAssets.IgnoreQueryFilters(), userId).Where(a => after == null || a.ArrivedAt > after);

    public async Task<IReadOnlyList<PurgeTarget>> ResolvePurgeAsync(Guid userId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => await PurgeQuery(db, userId, ids).ToListAsync(ct);

    internal static IQueryable<PurgeTarget> PurgeQuery(AnichronDbContext db, Guid userId, IReadOnlyCollection<Guid> ids)
    {
        var assets = db.MediaAssets.IgnoreQueryFilters();
        var requested = Listed(assets, userId).Where(a => ids.Contains(a.Id));
        return assets.SoftDeletedFor(userId)
            .Where(a => requested.Any(r => r.Id == a.Id || r.PairedAssetId == a.Id))
            .Select(a => new PurgeTarget(a.Id, a.StorageConfigId));
    }

    private static IQueryable<MediaAsset> Listed(IQueryable<MediaAsset> assets, Guid userId)
        => assets.SoftDeletedFor(userId).NotPairedMovOf(assets.OwnedBy(userId));

    internal static IQueryable<SoftDeletedAssetView> Query(AnichronDbContext db, Guid userId, KeysetCursor? after, int take)
    {
        return Listed(db.MediaAssets.IgnoreQueryFilters(), userId)
            .Page(after, a => a.LastSeenInStorage, a => a.Id, take)
            .Select(AssetMedia.Into<MediaAsset, SoftDeletedAssetView>(
                a => a,
                (a, media) => new SoftDeletedAssetView(
                    media,
                    a.Year,
                    a.Month,
                    a.Day,
                    a.FilePath,
                    a.LastSeenInStorage,
                    a.SoftDeleteReason!.Value)));
    }
}
