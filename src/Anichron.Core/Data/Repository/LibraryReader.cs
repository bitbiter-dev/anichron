using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

/// <summary>One list of the library as Settings shows it.</summary>
/// <param name="Total">The count of the whole list.</param>
/// <param name="Covers">The list's first assets, in its order, at most <see cref="ILibraryReader.MostCovers"/>.</param>
/// <param name="New">Whether an asset arrived in the list since the caller last opened it.</param>
public sealed record Shelf(int Total, IReadOnlyList<AssetMedia> Covers, bool New);

/// <summary>The caller's Hidden, Removed and Undated lists.</summary>
/// <param name="Hidden">The hidden assets; never new.</param>
/// <param name="Removed">The soft-deleted assets.</param>
/// <param name="Undated">The shown undated assets.</param>
public sealed record Library(Shelf Hidden, Shelf Removed, Shelf Undated);

/// <summary>Reads the caller's library: each list's total, first covers and whether something arrived since the last visit.</summary>
public interface ILibraryReader
{
    const int MostCovers = 3;

    Task<Library> ReadAsync(Guid userId, CancellationToken ct);
}

public sealed class EfLibraryReader(AnichronDbContext db, IAssetViewReader views, ISoftDeletedAssetReader removed) : ILibraryReader
{
    public async Task<Library> ReadAsync(Guid userId, CancellationToken ct)
    {
        var visits = await db.LibraryVisits
            .Where(v => v.UserId == userId)
            .ToDictionaryAsync(v => v.List, v => v.VisitedAt, ct);
        var lastUndated = LastVisit(visits, LibraryList.Undated);

        var hidden = await views.ReadPageAsync(userId, take => new HiddenAssets(null, take), ILibraryReader.MostCovers, ct);
        var undated = await views.ReadPageAsync(userId, take => new UndatedAssets(null, take), ILibraryReader.MostCovers, ct);
        var undatedNew = await views.CountAsync(userId, new UndatedArrivals(lastUndated), ct) > 0;
        var softDeleted = await removed.ReadPageAsync(userId, null, ILibraryReader.MostCovers, ct);
        var removedNew = await removed.AnyArrivedAsync(userId, LastVisit(visits, LibraryList.Removed), ct);

        return new Library(
            new Shelf(hidden.Total, [.. hidden.Items.Select(view => view.Media)], New: false),
            new Shelf(softDeleted.Total, [.. softDeleted.Items.Select(view => view.Media)], removedNew),
            new Shelf(undated.Total, [.. undated.Items.Select(view => view.Media)], undatedNew));
    }

    private static Instant? LastVisit(Dictionary<LibraryList, Instant> visits, LibraryList list)
        => visits.TryGetValue(list, out var at) ? at : null;
}
