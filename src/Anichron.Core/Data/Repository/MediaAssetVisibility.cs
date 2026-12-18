using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public static class MediaAssetVisibility
{
    public static IQueryable<MediaAsset> OwnedBy(this IQueryable<MediaAsset> assets, Guid userId)
        => assets.Where(a => a.StorageConfig.UserId == userId && !a.StorageConfig.IsDisabled);

    public static IQueryable<MediaAsset> VisibleTo(this IQueryable<MediaAsset> assets, Guid userId)
        => assets.OwnedBy(userId).Where(a => !a.IsSoftDeleted);

    public static IQueryable<MediaAsset> SoftDeletedFor(this IQueryable<MediaAsset> assets, Guid userId)
        => assets.OwnedBy(userId).Where(a => a.IsSoftDeleted);

    public static IQueryable<MediaAsset> NotHiddenFor(this IQueryable<MediaAsset> assets, Guid userId)
        => assets.Where(a => !a.Interactions.Any(i => i.UserId == userId && i.HiddenAt != null));

    public static IQueryable<MediaAsset> HiddenFor(this IQueryable<MediaAsset> assets, Guid userId)
        => assets.Where(a => a.Interactions.Any(i => i.UserId == userId && i.HiddenAt != null));

    /// <summary>
    /// What an admin's photo and video counts read: every row of a config, missing and soft-deleted ones included, and
    /// nothing but its count.
    /// </summary>
    /// <param name="assets">Every asset.</param>
    public static IQueryable<MediaAsset> CountedForAdmin(this IQueryable<MediaAsset> assets)
        => assets.IgnoreQueryFilters();

    /// <summary>The assets that arrived after a time, or all of them when there is none.</summary>
    /// <param name="assets">The assets to narrow.</param>
    /// <param name="after">The caller's last visit of the list, or <c>null</c> when never visited.</param>
    public static IQueryable<MediaAsset> ArrivedAfter(this IQueryable<MediaAsset> assets, Instant? after)
        => assets.Where(a => after == null || a.ArrivedAt > after);

    public static IQueryable<MediaAsset> NotPairedMovOf(this IQueryable<MediaAsset> assets, IQueryable<MediaAsset> livePhotos)
        => assets.Where(a => !livePhotos.Any(livePhoto => livePhoto.PairedAssetId == a.Id));
}
