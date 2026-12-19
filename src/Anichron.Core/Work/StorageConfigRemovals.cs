using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public interface IStorageConfigRemovals
{
    /// <summary>Deletes, cascading, every storage config being removed that has no running item.</summary>
    /// <param name="storageConfigId">Only this config, or null for every config being removed.</param>
    /// <param name="ct">Cancels the delete.</param>
    /// <returns>How many configs were deleted.</returns>
    Task<int> CompleteAsync(Guid? storageConfigId, CancellationToken ct);
}

public sealed class EfStorageConfigRemovals(AnichronDbContext db) : IStorageConfigRemovals
{
    // Stryker disable all
    public Task<int> CompleteAsync(Guid? storageConfigId, CancellationToken ct)
    {
        const string running = nameof(WorkItemStatus.Running);
        return db.Database.ExecuteSqlAsync($"""
            DELETE FROM "StorageConfigs" AS c
            WHERE c."IsRemoving"
              AND ({storageConfigId}::uuid IS NULL OR c."Id" = {storageConfigId})
              AND NOT EXISTS (
                  SELECT 1 FROM "WorkItems" AS w
                  WHERE w."StorageConfigId" = c."Id" AND w."Status" = {running})
            """, ct);
    }
}
