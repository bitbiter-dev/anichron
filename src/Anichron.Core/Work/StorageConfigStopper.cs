using Anichron.Core.Data;
using Anichron.Core.Domain;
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

public enum UserStopOutcome
{
    /// <summary>Nothing ran for the user's configs, so the user is deleted with them.</summary>
    Deleted = 1,

    /// <summary>The user's configs are disabled and their running items asked to cancel; the user remains.</summary>
    Stopping = 2,

    NotFound = 3,
}

public enum EnableOutcome
{
    /// <summary>The disabled config is enabled.</summary>
    Enabled = 1,

    /// <summary>The config was enabled already, so nothing changed.</summary>
    AlreadyEnabled = 2,

    /// <summary>The config is stopping, so it cannot be enabled until its running work has ended.</summary>
    Refused = 3,

    NotFound = 4,
}

/// <summary>What a stop or an enable does to a config in a given state, before anything is written.</summary>
public static class StopDecision
{
    /// <summary>Whether the config is stopping: being removed, or disabled while an item of it runs.</summary>
    /// <param name="isDisabled">Whether the config is disabled.</param>
    /// <param name="isRemoving">Whether the config is being removed.</param>
    /// <param name="running">Whether an item of the config is running.</param>
    public static bool IsStopping(bool isDisabled, bool isRemoving, bool running)
        => isRemoving || (isDisabled && running);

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
            _ when IsStopping(isDisabled, isRemoving, running) => StopOutcome.Refused,
            (StopAction.Disable, true, _, _) => StopOutcome.Disabled,
            _ => null,
        };

    /// <summary>Whether the stop marks the config as being removed.</summary>
    /// <param name="action">The stop asked for.</param>
    public static bool Removes(StopAction action) => action == StopAction.Remove;

    /// <summary>The outcome of a stop that went ahead.</summary>
    /// <param name="deleted">How many configs the stop deleted.</param>
    /// <param name="stillRunning">How many items of the config still run, asked to cancel.</param>
    public static StopOutcome Written(int deleted, int stillRunning)
        => (deleted > 0, stillRunning > 0) switch
        {
            (true, _) => StopOutcome.Removed,
            (_, true) => StopOutcome.Stopping,
            _ => StopOutcome.Disabled,
        };

    /// <summary>The outcome of a user's stop, which deletes the locked user when nothing of theirs still runs.</summary>
    /// <param name="stillRunning">How many items of the user's configs still run, asked to cancel.</param>
    public static UserStopOutcome UserWritten(int stillRunning)
        => stillRunning > 0 ? UserStopOutcome.Stopping : UserStopOutcome.Deleted;

    /// <summary>The outcome an enable ends with without writing, or null when it goes ahead.</summary>
    /// <param name="isDisabled">Whether the config is disabled.</param>
    /// <param name="isRemoving">Whether the config is being removed.</param>
    /// <param name="running">Whether an item of the config is running.</param>
    public static EnableOutcome? EnableSettled(bool isDisabled, bool isRemoving, bool running)
        => (IsStopping(isDisabled, isRemoving, running), isDisabled) switch
        {
            (true, _) => EnableOutcome.Refused,
            (_, true) => null,
            _ => EnableOutcome.AlreadyEnabled,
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

    /// <summary>Enables a disabled config unless it is stopping.</summary>
    /// <param name="storageConfigId">The config.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<EnableOutcome> EnableAsync(Guid storageConfigId, CancellationToken ct);
}

public interface IUserStopper
{
    /// <summary>
    /// Disables every storage config of a user, cancels their queued items and asks their running ones to cancel,
    /// then deletes the user with its configs when nothing of theirs still runs. The stop commits either way.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the stop.</param>
    Task<UserStopOutcome> StopUserAsync(Guid userId, CancellationToken ct);
}

public sealed class EfStorageConfigStopper(
    AnichronDbContext db,
    IWorkItemReader items,
    IWorkItemCanceller canceller,
    IStorageConfigRemovals removals) : IStorageConfigStopper, IUserStopper
{
    private sealed record ConfigState(bool IsDisabled, bool IsRemoving);

    private sealed record AffectedConfig(Guid Id, bool Owned);

    private sealed record LockedConfig(bool IsDisabled, bool IsRemoving, bool Running);

    // Stryker disable all
    public async Task<StopOutcome> StopAsync(Guid storageConfigId, StopAction action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await LockAsync(storageConfigId, ct) is not { } config)
            return StopOutcome.NotFound;
        if (StopDecision.Settled(action, config.IsDisabled, config.IsRemoving, config.Running) is { } settled)
            return settled;

        await db.Database.ExecuteSqlAsync($"""
            UPDATE "StorageConfigs" SET "IsDisabled" = TRUE, "IsRemoving" = {StopDecision.Removes(action)}
            WHERE "Id" = {storageConfigId}
            """, ct);
        var stillRunning = await canceller.CancelForConfigAsync(storageConfigId, ct);
        var deleted = await removals.CompleteAsync(storageConfigId, ct);
        await tx.CommitAsync(ct);
        return StopDecision.Written(deleted, stillRunning);
    }

    // Stryker disable all
    public async Task<UserStopOutcome> StopUserAsync(Guid userId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var found = await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "Users" WHERE "Id" = {userId} FOR UPDATE
            """).ToListAsync(ct);
        if (found.Count == 0)
            return UserStopOutcome.NotFound;

        const string queued = nameof(WorkItemStatus.Queued);
        const string running = nameof(WorkItemStatus.Running);
        var configs = await db.Database.SqlQuery<AffectedConfig>($"""
            SELECT "Id", "UserId" = {userId} AS "Owned" FROM "StorageConfigs"
            WHERE "UserId" = {userId}
               OR "Id" IN (
                    SELECT "StorageConfigId" FROM "WorkItems"
                    WHERE "RequestedBy" = {userId} AND "Status" IN ({queued}, {running}))
            ORDER BY "Id" FOR UPDATE
            """).ToListAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "StorageConfigs" SET "IsDisabled" = TRUE WHERE "UserId" = {userId}
            """, ct);
        var stillRunning = 0;
        foreach (var config in configs.Where(c => c.Owned))
            stillRunning += await canceller.CancelForConfigAsync(config.Id, ct);
        if (stillRunning == 0)
            await db.Database.ExecuteSqlAsync($"""DELETE FROM "Users" WHERE "Id" = {userId}""", ct);
        await tx.CommitAsync(ct);
        return StopDecision.UserWritten(stillRunning);
    }

    // Stryker disable all
    public async Task<EnableOutcome> EnableAsync(Guid storageConfigId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await LockAsync(storageConfigId, ct) is not { } config)
            return EnableOutcome.NotFound;
        if (StopDecision.EnableSettled(config.IsDisabled, config.IsRemoving, config.Running) is { } settled)
            return settled;

        await db.Database.ExecuteSqlAsync($"""
            UPDATE "StorageConfigs" SET "IsDisabled" = FALSE WHERE "Id" = {storageConfigId}
            """, ct);
        await tx.CommitAsync(ct);
        return EnableOutcome.Enabled;
    }

    // Stryker disable all
    private async Task<LockedConfig?> LockAsync(Guid storageConfigId, CancellationToken ct)
    {
        var states = await db.Database.SqlQuery<ConfigState>($"""
            SELECT "IsDisabled", "IsRemoving" FROM "StorageConfigs" WHERE "Id" = {storageConfigId} FOR UPDATE
            """).ToListAsync(ct);
        if (states is not [var state])
            return null;
        var running = (await items.RunningByConfigAsync([storageConfigId], ct)).Count > 0;
        return new LockedConfig(state.IsDisabled, state.IsRemoving, running);
    }
}
