using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Worker.Work;

/// <summary>A Worker's beat: it runs, and serves this scope, until <paramref name="ExpiresAt"/>.</summary>
/// <param name="Name">The Worker's name.</param>
/// <param name="UserId">The user it serves, or null for every user.</param>
/// <param name="SeenAt">When it beat.</param>
/// <param name="ExpiresAt">When it stops counting as running without another beat.</param>
/// <param name="ShortOfSpaceFreeBytes">The proxy disk's free bytes while it is short of space for this Worker, else null.</param>
public sealed record WorkerBeat(string Name, Guid? UserId, Instant SeenAt, Instant ExpiresAt, long? ShortOfSpaceFreeBytes);

public interface IWorkerPresenceStore
{
    /// <summary>Records the beat, creating the Worker's row or replacing what it held, and clears an item it gave up.</summary>
    /// <param name="beat">The beat.</param>
    /// <param name="ct">Cancels the write.</param>
    Task BeatAsync(WorkerBeat beat, CancellationToken ct);

    /// <summary>
    /// Marks the Worker as not running, last seen at <paramref name="now"/>, with the kind and owner of the item it gave
    /// up, if any.
    /// </summary>
    /// <param name="name">The Worker's name.</param>
    /// <param name="now">When it stopped.</param>
    /// <param name="givenUp">The item it stopped for, or null.</param>
    /// <param name="ct">Cancels the write.</param>
    Task StopAsync(string name, Instant now, Guid? givenUp, CancellationToken ct);

    /// <summary>Forgets the Workers that stopped running before the cutoff.</summary>
    /// <param name="cutoff">Workers expired before this go.</param>
    /// <param name="ct">Cancels the delete.</param>
    /// <returns>How many Workers were forgotten.</returns>
    Task<int> DeleteExpiredBeforeAsync(Instant cutoff, CancellationToken ct);
}

public sealed class EfWorkerPresenceStore(IDbContextFactory<AnichronDbContext> contexts) : IWorkerPresenceStore
{
    // Stryker disable all
    public async Task BeatAsync(WorkerBeat beat, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "WorkerPresences" ("Name", "UserId", "LastSeenAt", "ExpiresAt", "ShortOfSpaceFreeBytes")
            VALUES ({beat.Name}, {beat.UserId}, {beat.SeenAt}, {beat.ExpiresAt}, {beat.ShortOfSpaceFreeBytes})
            ON CONFLICT ("Name") DO UPDATE SET
                "UserId" = EXCLUDED."UserId",
                "LastSeenAt" = EXCLUDED."LastSeenAt",
                "ExpiresAt" = EXCLUDED."ExpiresAt",
                "ShortOfSpaceFreeBytes" = EXCLUDED."ShortOfSpaceFreeBytes",
                "AbandonedKind" = NULL,
                "AbandonedOwnerName" = NULL
            """,
            ct);
    }

    // Stryker disable all
    public async Task StopAsync(string name, Instant now, Guid? givenUp, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var item = db.WorkItems.Where(i => i.Id == givenUp);
        await db.WorkerPresences
            .Where(w => w.Name == name)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(w => w.LastSeenAt, now)
                    .SetProperty(w => w.ExpiresAt, now)
                    .SetProperty(w => w.AbandonedKind, _ => item.Select(i => (WorkKind?)i.Kind).FirstOrDefault())
                    .SetProperty(
                        w => w.AbandonedOwnerName,
                        _ => db.Users
                            .Where(u => db.StorageConfigs.Any(c => c.UserId == u.Id && item.Any(i => i.StorageConfigId == c.Id)))
                            .Select(u => u.Username)
                            .FirstOrDefault()),
                ct);
    }

    // Stryker disable all
    public async Task<int> DeleteExpiredBeforeAsync(Instant cutoff, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.WorkerPresences.Where(w => w.ExpiresAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
