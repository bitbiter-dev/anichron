using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data;

/// <summary>
/// Takes the user and storage config locks that come before a write, in the lock order. Call each inside a transaction;
/// the locks last until that ends. The order is a rule: <c>docs/architecture/work-queue.md</c>, "Lock order".
/// </summary>
public static class LockOrder
{
    /// <summary>Locks an item's requester, then its storage config, before the item is written.</summary>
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
            await db.LockUserAsync(userId, ct);

        if (storageConfigId is not { } configId)
            return true;

        var enabled = await db.Database.SqlQuery<bool>($"""
            SELECT NOT "IsDisabled" AS "Value" FROM "StorageConfigs" WHERE "Id" = {configId} FOR SHARE
            """).ToListAsync(ct);
        return enabled is [true];
    }

    /// <summary>Locks a user, then, in id order, the user's storage configs holding any of the assets.</summary>
    /// <param name="db">The context whose transaction takes the locks.</param>
    /// <param name="userId">The user.</param>
    /// <param name="assetIds">The assets whose configs to lock; another user's are left alone.</param>
    /// <param name="ct">Cancels the wait for a lock.</param>
    // Stryker disable all
    public static async Task LockUserThenConfigsOfAsync(
        this AnichronDbContext db, Guid userId, IReadOnlyCollection<Guid> assetIds, CancellationToken ct)
    {
        await db.LockUserAsync(userId, ct);
        var ids = assetIds.ToArray();
        await db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM "StorageConfigs"
            WHERE "UserId" = {userId}
              AND "Id" IN (SELECT "StorageConfigId" FROM "MediaAssets" WHERE "Id" = ANY({ids}))
            ORDER BY "Id" FOR KEY SHARE
            """, ct);
    }

    // Stryker disable all
    private static Task<int> LockUserAsync(this AnichronDbContext db, Guid userId, CancellationToken ct)
        => db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM "Users" WHERE "Id" = {userId} FOR KEY SHARE
            """, ct);
}
