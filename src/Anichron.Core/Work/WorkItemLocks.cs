using Anichron.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public static class WorkItemLocks
{
    /// <summary>
    /// Locks an item's requester, then its storage config, before the item is written as queued. Call it inside a
    /// transaction; the locks last until that ends. The order is a rule: <c>docs/architecture/work-queue.md</c>, "Lock order".
    /// </summary>
    /// <param name="db">The context whose transaction takes the locks.</param>
    /// <param name="requestedBy">The item's requester, or null when it has none.</param>
    /// <param name="storageConfigId">The item's storage config, or null when it is unscoped.</param>
    /// <param name="ct">Cancels the wait for a lock.</param>
    /// <returns>False when the item's config is disabled or gone, otherwise true.</returns>
    // Stryker disable all
    public static async Task<bool> LockRequesterThenConfigAsync(
        this AnichronDbContext db, Guid? requestedBy, Guid? storageConfigId, CancellationToken ct)
    {
        if (requestedBy is { } userId)
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR KEY SHARE
                """, ct);
        }

        if (storageConfigId is not { } configId)
            return true;

        var enabled = await db.Database.SqlQuery<bool>($"""
            SELECT NOT "IsDisabled" AS "Value" FROM "StorageConfigs" WHERE "Id" = {configId} FOR SHARE
            """).ToListAsync(ct);
        return enabled is [true];
    }
}
