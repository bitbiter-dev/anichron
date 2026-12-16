using Anichron.Core.Domain;
using System.Linq.Expressions;

namespace Anichron.Core.Data.Repository;

public static class LivePhotos
{
    /// <summary>
    /// Whether the asset is not a Live Photo: it has no paired video, or that video is soft-deleted. Reading it in memory
    /// needs the asset's <see cref="MediaAsset.PairedAsset"/> loaded.
    /// </summary>
    public static Expression<Func<MediaAsset, bool>> NotLive => a => a.PairedAssetId == null || a.PairedAsset!.IsSoftDeleted;
}
