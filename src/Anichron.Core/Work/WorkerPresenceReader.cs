using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

/// <summary>A Worker as the admin sees it.</summary>
/// <param name="Name">The claimant name it claims items under.</param>
/// <param name="Running">Whether its last beat has not expired.</param>
/// <param name="LastSeenAt">Its last beat, or its graceful stop.</param>
/// <param name="ServedUser">The username whose configs it serves, or null for every user's.</param>
/// <param name="Current">The running item it has claimed, or null when it runs none or is not running.</param>
/// <param name="Abandoned">The item it stopped for because the item did not stop when cancelled; null while it runs.</param>
/// <param name="ShortOfSpaceFreeBytes">
/// The proxy disk's free bytes while it is short of space for this Worker; null while there is enough or it is not running.
/// </param>
public sealed record WorkerView(
    string Name,
    bool Running,
    Instant LastSeenAt,
    string? ServedUser,
    WorkerItem? Current,
    WorkerAbandoned? Abandoned,
    long? ShortOfSpaceFreeBytes);

/// <summary>The item a Worker is running.</summary>
/// <param name="Id">The item.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="OwnerName">The username owning its storage config, or null for maintenance.</param>
public sealed record WorkerItem(Guid Id, WorkKind Kind, string? OwnerName);

/// <summary>The item a Worker gave up and stopped for, as it was when the Worker stopped.</summary>
/// <param name="Kind">Its kind.</param>
/// <param name="OwnerName">The username owning its storage config, or null for an unscoped item.</param>
public sealed record WorkerAbandoned(WorkKind Kind, string? OwnerName);

/// <summary>Whose storage configs the running Workers serve.</summary>
/// <param name="AllUsers">Whether a running Worker serves every user's.</param>
/// <param name="Users">The users a running per-user Worker serves.</param>
public sealed record WorkerCoverage(bool AllUsers, IReadOnlySet<Guid> Users)
{
    /// <summary>Whether a running Worker claims the items of a config this user owns.</summary>
    /// <param name="ownerId">The config's owner.</param>
    public bool Serves(Guid ownerId) => AllUsers || Users.Contains(ownerId);
}

public interface IWorkerPresenceReader
{
    /// <summary>Every recorded Worker by name, each with the running item it has claimed under a holding lease.</summary>
    /// <param name="now">The instant a Worker's expiry is compared with.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<IReadOnlyList<WorkerView>> ListAsync(Instant now, CancellationToken ct);

    /// <summary>Whose configs the Workers running at <paramref name="now"/> serve.</summary>
    /// <param name="now">The instant a Worker's expiry is compared with.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<WorkerCoverage> CoverageAsync(Instant now, CancellationToken ct);

    /// <summary>Whether the proxy disk is short of space for any Worker running at <paramref name="now"/>.</summary>
    /// <param name="now">The instant a Worker's expiry is compared with.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<bool> IsProxyDiskShortAsync(Instant now, CancellationToken ct);
}

public sealed class EfWorkerPresenceReader(AnichronDbContext db, IWorkItemReader items) : IWorkerPresenceReader
{
    public async Task<IReadOnlyList<WorkerView>> ListAsync(Instant now, CancellationToken ct)
    {
        var workers = await db.WorkerPresences
            .OrderBy(w => w.Name)
            .Select(w => new WorkerView(
                w.Name,
                w.ExpiresAt > now,
                w.LastSeenAt,
                db.Users.Where(u => u.Id == w.UserId).Select(u => u.Username).FirstOrDefault(),
                null,
                w.ExpiresAt <= now && w.AbandonedKind != null
                    ? new WorkerAbandoned(w.AbandonedKind.Value, w.AbandonedOwnerName)
                    : null,
                w.ExpiresAt > now ? w.ShortOfSpaceFreeBytes : null))
            .ToListAsync(ct);
        var current = await items.CurrentByClaimantAsync(now, ct);
        return [.. workers.Select(w => w.Running && current.TryGetValue(w.Name, out var item)
            ? w with { Current = new WorkerItem(item.Id, item.Kind, item.OwnerName) }
            : w)];
    }

    public async Task<WorkerCoverage> CoverageAsync(Instant now, CancellationToken ct)
    {
        var served = await db.WorkerPresences
            .Where(w => w.ExpiresAt > now)
            .Select(w => w.UserId)
            .Distinct()
            .ToListAsync(ct);
        return new WorkerCoverage(served.Contains(null), served.OfType<Guid>().ToHashSet());
    }

    public Task<bool> IsProxyDiskShortAsync(Instant now, CancellationToken ct)
        => db.WorkerPresences.AnyAsync(w => w.ExpiresAt > now && w.ShortOfSpaceFreeBytes != null, ct);
}
