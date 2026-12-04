using Anichron.Core.Data;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Worker.Work;

/// <summary>A Worker's beat: it runs, and serves this scope, until <paramref name="ExpiresAt"/>.</summary>
/// <param name="Name">The Worker's name.</param>
/// <param name="UserId">The user it serves, or null for every user.</param>
/// <param name="StartedAt">When its process started.</param>
/// <param name="SeenAt">When it beat.</param>
/// <param name="ExpiresAt">When it stops counting as running without another beat.</param>
public sealed record WorkerBeat(string Name, Guid? UserId, Instant StartedAt, Instant SeenAt, Instant ExpiresAt);

public interface IWorkerPresenceStore
{
    /// <summary>Records the beat, creating the Worker's row or replacing what it held.</summary>
    /// <param name="beat">The beat.</param>
    /// <param name="ct">Cancels the write.</param>
    Task BeatAsync(WorkerBeat beat, CancellationToken ct);

    /// <summary>Marks the Worker as not running, last seen at <paramref name="now"/>.</summary>
    /// <param name="name">The Worker's name.</param>
    /// <param name="now">When it stopped.</param>
    /// <param name="ct">Cancels the write.</param>
    Task StopAsync(string name, Instant now, CancellationToken ct);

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
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "WorkerPresences" ("Name", "UserId", "StartedAt", "LastSeenAt", "ExpiresAt")
            VALUES ({beat.Name}, {beat.UserId}, {beat.StartedAt}, {beat.SeenAt}, {beat.ExpiresAt})
            ON CONFLICT ("Name") DO UPDATE SET
                "UserId" = EXCLUDED."UserId",
                "StartedAt" = EXCLUDED."StartedAt",
                "LastSeenAt" = EXCLUDED."LastSeenAt",
                "ExpiresAt" = EXCLUDED."ExpiresAt"
            """,
            ct);
    }

    // Stryker disable all
    public async Task StopAsync(string name, Instant now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.WorkerPresences
            .Where(w => w.Name == name)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.LastSeenAt, now).SetProperty(w => w.ExpiresAt, now), ct);
    }

    // Stryker disable all
    public async Task<int> DeleteExpiredBeforeAsync(Instant cutoff, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.WorkerPresences.Where(w => w.ExpiresAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
