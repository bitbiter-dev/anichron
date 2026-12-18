using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public sealed record AssetView(
    AssetMedia Media,
    int? Year,
    int? Month,
    int? Day,
    LocalDateTime? DateCaptured,
    bool IsStarred,
    bool IsLiked,
    Guid? BurstId,
    Instant? HiddenAt,
    Instant ModifiedAt)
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
/// columns only, and may order and page the caller's rows. Undated assets are left out unless it lists them.
/// </summary>
public interface IAssetSelection
{
    AssetSet Set { get; }

    bool ListsUndated => false;

    IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets);

    IQueryable<InteractedAsset> Page(IQueryable<InteractedAsset> rows) => rows;
}

/// <summary>A selection that pages by keyset, and builds the cursor that continues it from its own sort key.</summary>
public interface IKeysetSelection : IAssetSelection
{
    /// <summary>The cursor that continues the list after a view.</summary>
    /// <param name="view">The last view of a page.</param>
    KeysetCursor CursorOf(AssetView view);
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

/// <summary>The caller's hidden assets, undated ones included, newest hidden first, as one page after a cursor.</summary>
/// <param name="After">The last row of the previous page, or <c>null</c> for the first page.</param>
/// <param name="Take">The most rows to read.</param>
public sealed record HiddenAssets(KeysetCursor? After, int Take) : IKeysetSelection
{
    public AssetSet Set => AssetSet.Hidden;

    public bool ListsUndated => true;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets) => assets;

    public IQueryable<InteractedAsset> Page(IQueryable<InteractedAsset> rows)
        => rows.Page(After, r => r.Interaction!.HiddenAt!.Value, r => r.Asset.Id, Take);

    public KeysetCursor CursorOf(AssetView view) => new(view.HiddenAt!.Value, view.Id);
}

/// <summary>The caller's shown undated assets, newest modified time first, as one page after a cursor.</summary>
/// <param name="After">The last row of the previous page, or <c>null</c> for the first page.</param>
/// <param name="Take">The most rows to read.</param>
public sealed record UndatedAssets(KeysetCursor? After, int Take) : IKeysetSelection
{
    public AssetSet Set => AssetSet.Shown;

    public bool ListsUndated => true;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets) => Undated(assets);

    internal static IQueryable<MediaAsset> Undated(IQueryable<MediaAsset> assets) => assets.Where(a => a.DateCaptured == null);

    public IQueryable<InteractedAsset> Page(IQueryable<InteractedAsset> rows)
        => rows.Page(After, r => r.Asset.FileModifiedAt, r => r.Asset.Id, Take);

    public KeysetCursor CursorOf(AssetView view) => new(view.ModifiedAt, view.Id);
}

/// <summary>The caller's shown undated assets that arrived after a time, or all of them when there is none.</summary>
/// <param name="After">The caller's last visit of the Undated list, or <c>null</c> when never visited.</param>
public sealed record UndatedArrivals(Instant? After) : IAssetSelection
{
    public AssetSet Set => AssetSet.Shown;

    public bool ListsUndated => true;

    public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets)
        => UndatedAssets.Undated(assets).ArrivedAfter(After);
}

/// <summary>A page of a selection's assets.</summary>
/// <param name="Items">The page's assets, in the selection's order.</param>
/// <param name="Next">The cursor of the next page, or <c>null</c> on the last page.</param>
/// <param name="Total">The count of the whole list.</param>
public sealed record AssetPage(IReadOnlyList<AssetView> Items, KeysetCursor? Next, int Total);

public static class AssetViewReaderExtensions
{
    /// <summary>A keyset-paged selection's assets as one page, with the count of the whole list.</summary>
    /// <param name="reader">Reads the page's views.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="selection">The selection that reads a page of the given number of rows after the cursor.</param>
    /// <param name="size">The most assets on the page.</param>
    /// <param name="ct">Cancels the queries.</param>
    public static async Task<AssetPage> ReadPageAsync(
        this IAssetViewReader reader,
        Guid userId,
        Func<int, IKeysetSelection> selection,
        int size,
        CancellationToken ct)
    {
        var whole = selection(size);
        var page = await KeysetPage.ReadAsync(size, take => reader.ReadAsync(userId, selection(take), ct), whole.CursorOf);
        var total = await reader.CountAsync(userId, whole, ct);
        return new AssetPage(page.Items, page.Next, total);
    }
}

/// <summary>
/// Reads the caller's visible assets in the set a selection declares and matching it, with the caller's own
/// interaction state, in one query.
/// </summary>
public interface IAssetViewReader
{
    Task<IReadOnlyList<AssetView>> ReadAsync(Guid userId, IAssetSelection selection, CancellationToken ct);

    /// <summary>Counts the caller's assets a selection lists, as <see cref="ReadAsync"/> lists them, without its page.</summary>
    /// <param name="userId">The caller.</param>
    /// <param name="selection">The selection to count.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<int> CountAsync(Guid userId, IAssetSelection selection, CancellationToken ct);

    /// <summary>Whether the caller has any asset a selection lists, as <see cref="ReadAsync"/> lists them.</summary>
    /// <param name="userId">The caller.</param>
    /// <param name="selection">The selection to look in.</param>
    /// <param name="ct">Cancels the query.</param>
    Task<bool> AnyAsync(Guid userId, IAssetSelection selection, CancellationToken ct);
}

public sealed class EfAssetViewReader(AnichronDbContext db) : IAssetViewReader
{
    public async Task<IReadOnlyList<AssetView>> ReadAsync(Guid userId, IAssetSelection selection, CancellationToken ct)
        => await Query(db, userId, selection).ToListAsync(ct);

    public Task<int> CountAsync(Guid userId, IAssetSelection selection, CancellationToken ct)
        => Selected(db, userId, selection).CountAsync(ct);

    public Task<bool> AnyAsync(Guid userId, IAssetSelection selection, CancellationToken ct)
        => Selected(db, userId, selection).AnyAsync(ct);

    internal static IQueryable<MediaAsset> Listed(AnichronDbContext db, Guid userId, AssetSet set, bool listsUndated = false)
    {
        var visible = db.MediaAssets.VisibleTo(userId);
        var inSet = set == AssetSet.Hidden ? visible.HiddenFor(userId) : visible.NotHiddenFor(userId);
        var listed = inSet.NotPairedMovOf(visible);
        return listsUndated ? listed : listed.Where(a => a.DateCaptured != null);
    }

    private static IQueryable<MediaAsset> Selected(AnichronDbContext db, Guid userId, IAssetSelection selection)
        => selection.Apply(Listed(db, userId, selection.Set, selection.ListsUndated));

    internal static IQueryable<AssetView> Query(AnichronDbContext db, Guid userId, IAssetSelection selection)
    {
        var rows = from a in Selected(db, userId, selection)
                   join i in db.Interactions.Where(i => i.UserId == userId) on a.Id equals i.AssetId into interactions
                   from i in interactions.DefaultIfEmpty()
                   select new InteractedAsset { Asset = a, Interaction = i };
        return selection.Page(rows).Select(AssetMedia.Into<InteractedAsset, AssetView>(
            r => r.Asset,
            (r, media) => new AssetView(
                media,
                r.Asset.Year,
                r.Asset.Month,
                r.Asset.Day,
                r.Asset.DateCaptured,
                r.Interaction != null && r.Interaction.IsStarred,
                r.Interaction != null && r.Interaction.IsLiked,
                r.Asset.BurstId,
                r.Interaction!.HiddenAt,
                r.Asset.FileModifiedAt)));
    }
}
