using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

/// <summary>
/// Records that the caller opened a list of their library, now. A visit at the same moment from another device
/// counts as success.
/// </summary>
public interface ILibraryVisitWriter
{
    Task MarkVisitedAsync(Guid userId, LibraryList list, CancellationToken ct);
}

public sealed class EfLibraryVisitWriter(AnichronDbContext db, TimeProvider time) : ILibraryVisitWriter
{
    // Stryker disable all
    public async Task MarkVisitedAsync(Guid userId, LibraryList list, CancellationToken ct)
    {
        var now = Instant.FromDateTimeOffset(time.GetUtcNow());
        var name = db.Model.FindEntityType(typeof(LibraryVisit))!
            .FindProperty(nameof(LibraryVisit.List))!
            .GetTypeMapping().Converter!.ConvertToProvider(list);
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "LibraryVisits" ("UserId", "List", "VisitedAt")
            VALUES ({userId}, {name}, {now})
            ON CONFLICT ("UserId", "List") DO UPDATE SET "VisitedAt" = excluded."VisitedAt"
            """,
            ct);
    }
}
