using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public sealed record InteractionChange(bool? Starred, bool? Liked, bool? Hidden);

public sealed record InteractionState(bool Starred, bool Liked, bool Hidden);

/// <summary>
/// Applies a change to the caller's own interaction with an asset they can see; a <c>null</c> flag keeps its
/// stored value, a hide stamps the current time even on a hidden asset, and the row is created on the first
/// change. Returns <c>null</c> when the asset is not visible to the caller.
/// </summary>
public interface IAssetInteractionWriter
{
    Task<InteractionState?> ApplyAsync(Guid userId, Guid assetId, InteractionChange change, CancellationToken ct);

    /// <summary>
    /// Hides or unhides the caller's assets among <paramref name="assetIds"/> in one save, stamping every hide with
    /// one time; an unhide creates no row.
    /// </summary>
    /// <param name="userId">The caller.</param>
    /// <param name="assetIds">The assets to change; ids not visible to the caller are skipped.</param>
    /// <param name="hidden">Whether to hide or unhide them.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>The ids it applied.</returns>
    Task<IReadOnlyList<Guid>> SetHiddenAsync(Guid userId, IReadOnlyCollection<Guid> assetIds, bool hidden, CancellationToken ct);
}

/// <summary>Runs one interaction write in a transaction that first takes the caller's locks in the lock order.</summary>
internal interface IInteractionTransaction
{
    Task<T> RunAsync<T>(Guid userId, IReadOnlyCollection<Guid> assetIds, Func<Task<T>> write, CancellationToken ct);
}

internal sealed class EfInteractionTransaction(AnichronDbContext db) : IInteractionTransaction
{
    // Stryker disable all
    public async Task<T> RunAsync<T>(Guid userId, IReadOnlyCollection<Guid> assetIds, Func<Task<T>> write, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockUserThenConfigsOfAsync(userId, assetIds, ct);
        var result = await write();
        await tx.CommitAsync(ct);
        return result;
    }
}

public sealed class EfAssetInteractionWriter : IAssetInteractionWriter
{
    private readonly AnichronDbContext db;
    private readonly TimeProvider time;
    private readonly IInteractionTransaction transaction;

    public EfAssetInteractionWriter(AnichronDbContext db, TimeProvider time)
        : this(db, time, new EfInteractionTransaction(db))
    {
    }

    internal EfAssetInteractionWriter(AnichronDbContext db, TimeProvider time, IInteractionTransaction transaction)
    {
        this.db = db;
        this.time = time;
        this.transaction = transaction;
    }

    internal sealed record VisibleAsset(Guid Id, AssetInteraction? Interaction);

    public Task<InteractionState?> ApplyAsync(Guid userId, Guid assetId, InteractionChange change, CancellationToken ct)
        => RetriedOnceAsync(userId, [assetId], () => TryApplyAsync(userId, assetId, change, ct), ct);

    public Task<IReadOnlyList<Guid>> SetHiddenAsync(Guid userId, IReadOnlyCollection<Guid> assetIds, bool hidden, CancellationToken ct)
        => RetriedOnceAsync(userId, assetIds, () => TrySetHiddenAsync(userId, assetIds, hidden, ct), ct);

    private async Task<T> RetriedOnceAsync<T>(
        Guid userId, IReadOnlyCollection<Guid> assetIds, Func<Task<T>> write, CancellationToken ct)
    {
        try
        {
            return await transaction.RunAsync(userId, assetIds, write, ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(InteractionIndexNames.OnePerUserAndAsset))
        {
            db.ChangeTracker.Clear();
            return await transaction.RunAsync(userId, assetIds, write, ct);
        }
    }

    private async Task<IReadOnlyList<Guid>> TrySetHiddenAsync(Guid userId, IReadOnlyCollection<Guid> assetIds, bool hidden, CancellationToken ct)
    {
        var assets = await Query(db, userId, assetIds).ToListAsync(ct);
        Instant? hiddenAt = hidden ? Instant.FromDateTimeOffset(time.GetUtcNow()) : null;
        foreach (var asset in assets)
        {
            var interaction = asset.Interaction;
            if (interaction is null)
            {
                if (!hidden)
                    continue;

                interaction = new AssetInteraction { UserId = userId, AssetId = asset.Id };
                db.Interactions.Add(interaction);
            }

            interaction.HiddenAt = hiddenAt;
        }

        await db.SaveChangesAsync(ct);
        return [.. assets.Select(asset => asset.Id)];
    }

    private async Task<InteractionState?> TryApplyAsync(Guid userId, Guid assetId, InteractionChange change, CancellationToken ct)
    {
        var asset = await Query(db, userId, [assetId]).FirstOrDefaultAsync(ct);
        if (asset is null)
            return null;

        var interaction = asset.Interaction;
        if (interaction is null)
        {
            if (change is { Starred: null, Liked: null, Hidden: null })
                return new InteractionState(Starred: false, Liked: false, Hidden: false);

            interaction = new AssetInteraction { UserId = userId, AssetId = assetId };
            db.Interactions.Add(interaction);
        }

        interaction.IsStarred = change.Starred ?? interaction.IsStarred;
        interaction.IsLiked = change.Liked ?? interaction.IsLiked;
        interaction.HiddenAt = change.Hidden switch
        {
            true => Instant.FromDateTimeOffset(time.GetUtcNow()),
            false => null,
            null => interaction.HiddenAt,
        };
        await db.SaveChangesAsync(ct);
        return new InteractionState(interaction.IsStarred, interaction.IsLiked, interaction.HiddenAt is not null);
    }

    internal static IQueryable<VisibleAsset> Query(AnichronDbContext db, Guid userId, IReadOnlyCollection<Guid> assetIds)
        => db.MediaAssets.VisibleTo(userId)
            .Where(a => assetIds.Contains(a.Id))
            .Select(a => new VisibleAsset(a.Id, a.Interactions.FirstOrDefault(i => i.UserId == userId)));
}
