using Anichron.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public enum StopAction
{
    Disable = 1,
    Remove = 2,
}

public enum StopOutcome
{
    /// <summary>The config is disabled and nothing runs for it.</summary>
    Disabled = 1,

    /// <summary>The config is disabled or being removed, and its running item is asked to cancel.</summary>
    Stopping = 2,

    Removed = 3,

    /// <summary>The config is already stopping, so nothing changed.</summary>
    Refused = 4,

    NotFound = 5,
}

/// <summary>What a stop does to a config in a given state, before anything is written.</summary>
public static class StopDecision
{
    /// <summary>The outcome a stop ends with without writing, or null when it goes ahead.</summary>
    /// <param name="action">The stop asked for.</param>
    /// <param name="isDisabled">Whether the config is disabled.</param>
    /// <param name="isRemoving">Whether the config is being removed.</param>
    /// <param name="running">Whether an item of the config is running.</param>
    public static StopOutcome? Settled(StopAction action, bool isDisabled, bool isRemoving, bool running)
        => (action, isDisabled, isRemoving, running) switch
        {
            (StopAction.Remove, _, true, true) => StopOutcome.Stopping,
            (StopAction.Remove, _, true, false) => null,
            (_, _, true, _) or (_, true, _, true) => StopOutcome.Refused,
            (StopAction.Disable, true, _, _) => StopOutcome.Disabled,
            _ => null,
        };

    /// <summary>The outcome of a stop that went ahead.</summary>
    /// <param name="removed">Whether the config was deleted.</param>
    /// <param name="stillRunning">Whether an item of the config still runs, asked to cancel.</param>
    public static StopOutcome Written(bool removed, bool stillRunning)
        => (removed, stillRunning) switch
        {
            (true, _) => StopOutcome.Removed,
            (_, true) => StopOutcome.Stopping,
            _ => StopOutcome.Disabled,
        };
}

public interface IStorageConfigStopper
{
    /// <summary>
    /// Disables or removes a storage config at once: its queued items are cancelled and its running item is
    /// asked to cancel. A removal completes now when nothing runs, otherwise once its running item ends.
    /// </summary>
    /// <param name="storageConfigId">The config.</param>
    /// <param name="action">Disable or remove.</param>
    /// <param name="ct">Cancels the stop.</param>
    Task<StopOutcome> StopAsync(Guid storageConfigId, StopAction action, CancellationToken ct);
}

public sealed class EfStorageConfigStopper(
    AnichronDbContext db,
    IWorkItemReader items,
    IWorkItemCanceller canceller,
    IStorageConfigRemovals removals) : IStorageConfigStopper
{
    private sealed record ConfigState(bool IsDisabled, bool IsRemoving);

    // Stryker disable all
    public async Task<StopOutcome> StopAsync(Guid storageConfigId, StopAction action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var states = await db.Database.SqlQuery<ConfigState>($"""
            SELECT "IsDisabled", "IsRemoving" FROM "StorageConfigs" WHERE "Id" = {storageConfigId} FOR UPDATE
            """).ToListAsync(ct);
        if (states is not [var state])
            return StopOutcome.NotFound;

        var running = (await items.RunningByConfigAsync([storageConfigId], ct)).Count > 0;
        if (StopDecision.Settled(action, state.IsDisabled, state.IsRemoving, running) is { } settled)
            return settled;

        var removing = action == StopAction.Remove;
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "StorageConfigs" SET "IsDisabled" = TRUE, "IsRemoving" = {removing} WHERE "Id" = {storageConfigId}
            """, ct);
        var stillRunning = await canceller.CancelForConfigAsync(storageConfigId, ct) > 0;
        var removed = removing && await removals.CompleteAsync(storageConfigId, ct) > 0;
        await tx.CommitAsync(ct);
        return StopDecision.Written(removed, stillRunning);
    }
}
