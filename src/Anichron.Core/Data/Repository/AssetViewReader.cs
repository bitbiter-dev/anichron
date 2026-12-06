using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public sealed record AssetView(
    AssetMedia Media,
    int Year,
    int Month,
    int Day,
    LocalDateTime DateCaptured,
    bool IsStarred,
    bool IsLiked,
    Guid? BurstId,
    Instant? HiddenAt)
{
    public Guid Id => Media.Id;
}

public enum AssetSet
{
    Shown = 0,
    Hidden = 1,
}

public sealed class InteractedAsset
{
    public required MediaAsset Asset { get; init; }
    public AssetInteraction? Interaction { get; init; }
}

/// <summary>
/// Narrows the assets an <see cref="IAssetViewReader"/> returns from the set it declares, filtering on entity
/// columns only, and may order and page the caller's rows.
/// </summary>
public interface IAssetSelection
{
    AssetSet Set { get; }

    IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets);

    IQueryable<InteractedAsset> Page(IQueryable<InteractedAsset> rows) => rows;
}

public sealed record AssetsById(IReadOnlyCollection<Guid> Ids) : IAssetSelection
{
    public AssetSet Set => AssetSet.Shown;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets)
        => assets.Where(a => Ids.Contains(a.Id));
}

public sealed record BurstMembers(Guid BurstId) : IAssetSelection
{
    public AssetSet Set => AssetSet.Shown;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets)
        => assets.Where(a => a.BurstId == BurstId);
}

/// <summary>The caller's hidden assets, newest hidden first, as one page after a cursor.</summary>
/// <param name="After">The last row of the previous page, or <c>null</c> for the first page.</param>
/// <param name="Take">The most rows to read.</param>
public sealed record HiddenAssets(KeysetCursor? After, int Take) : IAssetSelection
{
    public AssetSet Set => AssetSet.Hidden;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets) => assets;

    public IQueryable<InteractedAsset> Page(IQueryable<InteractedAsset> rows)
        => rows.Page(After, r => r.Interaction!.HiddenAt!.Value, r => r.Asset.Id, Take);
}

/// <summary>A page of the caller's hidden assets.</summary>
/// <param name="Items">The page's assets, newest hidden first.</param>
/// <param name="Next">The cursor of the next page, or <c>null</c> on the last page.</param>
/// <param name="Total">The count of the whole list.</param>
public sealed record HiddenPage(IReadOnlyList<AssetView> Items, KeysetCursor? Next, int Total);

public static class AssetViewReaderExtensions
{
    /// <summary>The caller's hidden assets as one page after a cursor, newest hidden first, with the list's total.</summary>
    /// <param name="reader">Reads the page's views.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="after">The last row of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="size">The most assets on the page.</param>
    /// <param name="ct">Cancels the query.</param>
    public static async Task<HiddenPage> ReadHiddenPageAsync(
        this IAssetViewReader reader, Guid userId, KeysetCursor? after, int size, CancellationToken ct)
    {
        var page = await KeysetPage.ReadAsync(
            size,
            take => reader.ReadAsync(userId, new HiddenAssets(after, take), ct),
            view => new KeysetCursor(view.HiddenAt!.Value, view.Id));
        var total = await reader.CountAsync(userId, new HiddenAssets(after, size), ct);
        return new HiddenPage(page.Items, page.Next, total);
    }
}

/// <summary>
/// Reads the caller's visible assets in the set a selection declares and matching it, with the caller's own
/// interaction state, in one query.
/// </summary>
public interface IAssetViewReader
{
    Task<IReadOnlyList<AssetView>> ReadAsync(Guid userId, IAssetSelection selection, CancellationToken ct);

    /// <summary>Counts what <see cref="ReadAsync"/> would return before the selection pages it.</summary>
    /// <param name="userId">The caller.</param>
    /// <param name="selection">The set and the assets in it to count.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<int> CountAsync(Guid userId, IAssetSelection selection, CancellationToken ct);
}

public sealed class EfAssetViewReader(AnichronDbContext db) : IAssetViewReader
{
    public async Task<IReadOnlyList<AssetView>> ReadAsync(Guid userId, IAssetSelection selection, CancellationToken ct)
        => await Query(db, userId, selection).ToListAsync(ct);

    public Task<int> CountAsync(Guid userId, IAssetSelection selection, CancellationToken ct)
        => selection.Apply(Listed(db, userId, selection.Set)).CountAsync(ct);

    internal static IQueryable<MediaAsset> Listed(AnichronDbContext db, Guid userId, AssetSet set)
    {
        var visible = db.MediaAssets.VisibleTo(userId);
        var inSet = set == AssetSet.Hidden ? visible.HiddenFor(userId) : visible.NotHiddenFor(userId);
        return inSet.NotPairedMovOf(visible).Where(a => a.DateCaptured != null);
    }

    internal static IQueryable<AssetView> Query(AnichronDbContext db, Guid userId, IAssetSelection selection)
    {
        var rows = from a in selection.Apply(Listed(db, userId, selection.Set))
                   join i in db.Interactions.Where(i => i.UserId == userId) on a.Id equals i.AssetId into interactions
                   from i in interactions.DefaultIfEmpty()
                   select new InteractedAsset { Asset = a, Interaction = i };
        return selection.Page(rows).Select(AssetMedia.Into<InteractedAsset, AssetView>(
            r => r.Asset,
            (r, media) => new AssetView(
                media,
                r.Asset.Year!.Value,
                r.Asset.Month!.Value,
                r.Asset.Day!.Value,
                r.Asset.DateCaptured!.Value,
                r.Interaction != null && r.Interaction.IsStarred,
                r.Interaction != null && r.Interaction.IsLiked,
                r.Asset.BurstId,
                r.Interaction!.HiddenAt)));
    }
}
