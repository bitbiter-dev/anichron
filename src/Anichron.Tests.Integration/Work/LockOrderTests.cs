using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Time;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Work;

public sealed class LockOrderTests(PostgresServer server)
{
    private static readonly Duration Lease = Duration.FromSeconds(60);
    private const string Claimant = "held";
    private const string Claims = $"""BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (NEW."ClaimedBy" = '{Claimant}')""";
    private const string Inserts = """BEFORE INSERT ON "WorkItems" FOR EACH ROW""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => WorkDatabase.Start + Duration.FromSeconds(seconds);

    private sealed record Race<TOutcome>(ClaimedWork? Claimed, TOutcome Outcome, WorkItem Running, WorkItem Queued);

    private async Task<Race<TOutcome>> RaceAClaimAsync<TOutcome>(
        WorkDatabase work, Guid config, Guid? requestedBy, Func<Task<TOutcome>> stop)
    {
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Claims, Ct);
        var running = (await work.TryEnqueueAsync(new ScopedPayload(config), Ct, requestedBy))!.Id;
        await using var rival = work.CreateDbContext();
        await using var transaction = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync(
            $"""UPDATE "WorkItems" SET "Status" = 'Running', "Attempt" = 1 WHERE "Id" = {running}""", Ct);
        var queued = (await work.TryEnqueueAsync(new ScopedPayload(config), Ct, requestedBy))!.Id;

        var claiming = work.Store.ClaimAsync(Claimant, null, At(2), Lease, Ct);
        var claimer = await gate.BlockedByAsync(gate.Backend, claiming, Ct);
        await transaction.CommitAsync(Ct);
        var stopping = stop();
        await gate.BlockedByAsync(claimer, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(claiming, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        return new Race<TOutcome>(
            await claiming, await stopping, await work.ItemAsync(running, Ct), await work.ItemAsync(queued, Ct));
    }

    [Fact]
    public async Task StopAsync_WhileAClaimHoldsAnItemOfTheConfig_StopsAndTheClaimGetsNothingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var config = await work.ConfigAsync("mira", Ct);

        var race = await RaceAClaimAsync(work, config, null, () => work.StopAsync(config, StopAction.Disable, Ct));

        (race.Claimed, race.Outcome).Should().Be((null, StopOutcome.Stopping));
        race.Running.CancelRequestedAt.Should().NotBeNull();
        race.Queued.Status.Should().Be(WorkItemStatus.Cancelled);
    }

    [Fact]
    public async Task StopUserAsync_WhileAClaimHoldsAnItemOfTheUsersConfig_StopsAndTheClaimGetsNothingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);

        var race = await RaceAClaimAsync(work, configs[0], null, () => work.StopUserAsync(user, Ct));

        (race.Claimed, race.Outcome).Should().Be((null, UserStopOutcome.Stopping));
        race.Running.CancelRequestedAt.Should().NotBeNull();
        race.Queued.Status.Should().Be(WorkItemStatus.Cancelled);
    }

    [Fact]
    public async Task StopUserAsync_WhileAClaimHoldsAnItemTheUserRequestedElsewhere_DeletesTheUserAndLeavesTheWorkAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (admin, _) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var config = await work.ConfigAsync("alice", Ct);

        var race = await RaceAClaimAsync(work, config, admin, () => work.StopUserAsync(admin, Ct));

        (race.Claimed, race.Outcome).Should().Be((null, UserStopOutcome.Deleted));
        (await work.UserExistsAsync(admin, Ct)).Should().BeFalse();
        (race.Running.Status, race.Running.CancelRequestedAt, race.Running.RequestedBy)
            .Should().Be((WorkItemStatus.Running, null, null));
        (race.Queued.Status, race.Queued.RequestedBy).Should().Be((WorkItemStatus.Queued, null));
        (await work.FindConfigAsync(config, Ct))!.IsDisabled.Should().BeFalse();
    }

    [Fact]
    public async Task StopUserAsync_WhileTheUserQueuesWorkOnTheirOwnConfig_DeletesTheUserWithThatWorkAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Inserts, Ct);

        var enqueuing = work.TryEnqueueAsync(new ScopedPayload(configs[0]), Ct, user);
        var enqueuer = await gate.BlockedByAsync(gate.Backend, enqueuing, Ct);
        var stopping = work.StopUserAsync(user, Ct);
        await gate.BlockedByAsync(enqueuer, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(enqueuing, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await enqueuing)!.Created.Should().BeTrue();
        (await stopping).Should().Be(UserStopOutcome.Deleted);
        (await work.UserExistsAsync(user, Ct)).Should().BeFalse();
        (await work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task ClaimAsync_ConfigBeingStopped_PassesOverItWithoutWaitingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var stopping = await work.ConfigAsync("mira", Ct);
        var other = await work.ConfigAsync("alice", Ct);
        await work.EnqueueAsync(new ScopedPayload(stopping), Ct);
        work.Clock.Now = At(1);
        var unscoped = await work.EnqueueAsync(new UnkeyedPayload(1), Ct);
        work.Clock.Now = At(2);
        var scoped = await work.EnqueueAsync(new ScopedPayload(other), Ct);
        await using var stop = work.CreateDbContext();
        await using var transaction = await stop.Database.BeginTransactionAsync(Ct);
        await stop.Database.ExecuteSqlAsync($"""SELECT 1 FROM "StorageConfigs" WHERE "Id" = {stopping} FOR UPDATE""", Ct);

        var claimed = new List<Guid?>();
        for (var n = 0; n < 3; n++)
        {
            var claim = await work.Store.ClaimAsync("worker", null, At(3), Lease, Ct)
                .WaitAsync(Timeline.DefaultSilenceLimit, Ct);
            claimed.Add(claim?.Attempt.Id);
        }

        claimed.Should().Equal(unscoped, scoped, null);
    }

    private static readonly Guid FirstById = Guid.Parse("10000000-0000-0000-0000-000000000000");
    private static readonly Guid LastById = Guid.Parse("20000000-0000-0000-0000-000000000000");

    private const string Requeues =
        """BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (OLD."Status" = 'Running' AND NEW."Status" = 'Queued')""";

    private static string Deleting(string table, Guid id)
        => $"""BEFORE DELETE ON "{table}" FOR EACH ROW WHEN (OLD."Id" = '{id}')""";

    private static async Task<Guid> FinishedAsync(WorkDatabase work, Guid config, Guid? requestedBy)
    {
        var id = (await work.TryEnqueueAsync(new ScopedPayload(config), Ct, requestedBy))!.Id;
        await work.CancelAsync(id, Ct);
        return id;
    }

    private async Task<ClaimedWork> RunningWithAFreeSlotBeforeItAsync<TPayload>(WorkDatabase work, TPayload payload, Guid? requestedBy)
        where TPayload : IWorkPayload
    {
        work.Clock.Now = At(1);
        var filler = await work.EnqueueAsync(new UnkeyedPayload(0), Ct);
        work.Clock.Now = At(0);
        await work.TryEnqueueAsync(payload, Ct, requestedBy);
        var running = (await work.Store.ClaimAsync("worker", null, At(1), Lease, Ct))!;
        await work.DeleteItemAndVacuumAsync(server, filler, Ct);
        return running;
    }

    [Fact]
    public async Task StopUserAsync_TwoUsersEachWithFinishedWorkOnTheOthersConfig_BothDeletedAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (mira, miras) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var (alice, alices) = await work.UserWithConfigsAsync("alice", 1, Ct);
        var onAlices = await FinishedAsync(work, alices[0], mira);
        await FinishedAsync(work, miras[0], alice);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, $"""
            BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (OLD."Id" = '{onAlices}' AND NEW."RequestedBy" IS NULL)
            """, Ct);

        var first = work.StopUserAsync(mira, Ct);
        var firstStopper = await gate.BlockedByAsync(gate.Backend, first, Ct);
        var second = work.StopUserAsync(alice, Ct);
        await gate.BlockedByAsync(firstStopper, second, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(first, second).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await first, await second).Should().Be((UserStopOutcome.Deleted, UserStopOutcome.Deleted));
        (await work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task CompleteAsync_WhileTheOwnersDeletionLocksTheirRemovingConfigs_BothSettleAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var user = await work.UserWithConfigsInOrderAsync("mira", [LastById, FirstById], Ct);
        await work.MarkRemovingAsync(LastById, Ct);
        await work.MarkRemovingAsync(FirstById, Ct);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Deleting("StorageConfigs", LastById), Ct);

        var removing = work.CompleteRemovalsAsync(null, Ct);
        var remover = await gate.BlockedByAsync(gate.Backend, removing, Ct);
        var stopping = work.StopUserAsync(user, Ct);
        await gate.BlockedByAsync(remover, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(removing, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping).Should().Be(UserStopOutcome.Deleted);
        (await work.FindConfigAsync(LastById, Ct), await work.FindConfigAsync(FirstById, Ct)).Should().Be((null, null));
    }

    [Fact]
    public async Task CompleteAsync_ConfigLockedByAStop_PassesOverItWithoutWaitingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        await work.UserWithConfigsInOrderAsync("mira", [FirstById, LastById], Ct);
        await work.MarkRemovingAsync(LastById, Ct);
        await work.MarkRemovingAsync(FirstById, Ct);
        await using var stop = work.CreateDbContext();
        await using var transaction = await stop.Database.BeginTransactionAsync(Ct);
        await stop.Database.ExecuteSqlAsync($"""SELECT 1 FROM "StorageConfigs" WHERE "Id" = {FirstById} FOR UPDATE""", Ct);

        var deleted = await work.CompleteRemovalsAsync(null, Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        deleted.Should().Be(1);
        (await work.FindConfigAsync(LastById, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task ReleaseAsync_WhileAStopCancelsASameKeyItemQueuedMeanwhile_CancelsTheReleasedItemAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var config = await work.ConfigAsync("mira", Ct);
        var running = await RunningWithAFreeSlotBeforeItAsync(work, new KeyedScopedPayload(config, "key"), null);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Requeues, Ct);

        var releasing = work.Store.ReleaseAsync(running.Attempt, At(2), Ct);
        var releaser = await gate.BlockedByAsync(gate.Backend, releasing, Ct);
        var queued = (await work.TryEnqueueAsync(new KeyedScopedPayload(config, "key"), Ct))!.Id;
        var stopping = work.StopAsync(config, StopAction.Disable, Ct);
        await gate.BlockedByAsync(releaser, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(releasing, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping).Should().Be(StopOutcome.Stopping);
        (await work.ItemAsync(running.Attempt.Id, Ct)).Status.Should().Be(WorkItemStatus.Cancelled);
        (await work.ItemAsync(queued, Ct)).Status.Should().Be(WorkItemStatus.Cancelled);
    }

    [Fact]
    public async Task RecoverExpiredLeasesAsync_WhileTheRequestersDeletionClearsASameKeyItemQueuedMeanwhile_SupersedesTheRecoveredItemAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (admin, _) = await work.UserWithConfigsAsync("mira", 0, Ct);
        var running = await RunningWithAFreeSlotBeforeItAsync(work, new KeyedPayload("key"), admin);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Requeues, Ct);

        var recovering = work.Store.RecoverExpiredLeasesAsync(At(62), 3, Ct);
        var recoverer = await gate.BlockedByAsync(gate.Backend, recovering, Ct);
        var queued = (await work.TryEnqueueAsync(new KeyedPayload("key"), Ct, admin))!.Id;
        var stopping = work.StopUserAsync(admin, Ct);
        await gate.BlockedByAsync(recoverer, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(recovering, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping).Should().Be(UserStopOutcome.Deleted);
        var recovered = await work.ItemAsync(running.Attempt.Id, Ct);
        (recovered.Status, recovered.Error).Should().Be((WorkItemStatus.Cancelled, EfWorkItemStore.SupersededError));
        var waiting = await work.ItemAsync(queued, Ct);
        (waiting.Status, waiting.RequestedBy).Should().Be((WorkItemStatus.Queued, null));
    }

    [Fact]
    public async Task EnqueueAsync_UnscopedWhileTheRequestersDeletionWaitsForARelease_GoesThroughWithoutWaitingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (admin, _) = await work.UserWithConfigsAsync("mira", 0, Ct);
        await work.TryEnqueueAsync(new KeyedPayload("key"), Ct, admin);
        var running = (await work.Store.ClaimAsync("worker", null, At(1), Lease, Ct))!;
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Requeues, Ct);

        var releasing = work.Store.ReleaseAsync(running.Attempt, At(2), Ct);
        var releaser = await gate.BlockedByAsync(gate.Backend, releasing, Ct);
        var stopping = work.StopUserAsync(admin, Ct);
        await gate.BlockedByAsync(releaser, stopping, Ct);
        var enqueued = await work.TryEnqueueAsync(new KeyedPayload("key"), Ct, admin).WaitAsync(Timeline.DefaultSilenceLimit, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(releasing, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping).Should().Be(UserStopOutcome.Deleted);
        var released = await work.ItemAsync(running.Attempt.Id, Ct);
        (released.Status, released.Error).Should().Be((WorkItemStatus.Cancelled, EfWorkItemStore.SupersededError));
        var waiting = await work.ItemAsync(enqueued!.Id, Ct);
        (waiting.Status, waiting.RequestedBy).Should().Be((WorkItemStatus.Queued, null));
    }

    [Fact]
    public async Task RecoverExpiredLeasesAsync_StalledItemsWhileTheirOwnersDeletionCancelsThem_BothSettleAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var user = await work.UserWithConfigsInOrderAsync("mira", [FirstById, LastById], Ct);
        var onLast = await work.EnqueueAsync(new ScopedPayload(LastById), Ct);
        work.Clock.Now = At(1);
        var onFirst = await work.EnqueueAsync(new ScopedPayload(FirstById), Ct);
        await work.Store.ClaimAsync("worker", null, At(1), Lease, Ct);
        await work.Store.ClaimAsync("worker", null, At(1), Lease, Ct);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, $"""
            BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (OLD."Id" = '{onLast}' AND NEW."Status" = 'Failed')
            """, Ct);

        var recovering = work.Store.RecoverExpiredLeasesAsync(At(62), 1, Ct);
        var recoverer = await gate.BlockedByAsync(gate.Backend, recovering, Ct);
        var stopping = work.StopUserAsync(user, Ct);
        await gate.BlockedByAsync(recoverer, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(recovering, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping).Should().Be(UserStopOutcome.Stopping);
        (await work.ItemAsync(onLast, Ct)).Status.Should().Be(WorkItemStatus.Failed);
        (await work.ItemAsync(onFirst, Ct)).Status.Should().Be(WorkItemStatus.Cancelled);
    }

    [Fact]
    public async Task DeleteFinishedBeforeAsync_WhileTheOwnersDeletionReachesTheItems_BothSettleAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var user = await work.UserWithConfigsInOrderAsync("mira", [FirstById, LastById], Ct);
        var onLast = await FinishedAsync(work, LastById, null);
        await FinishedAsync(work, FirstById, null);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Deleting("WorkItems", onLast), Ct);

        var retaining = work.Store.DeleteFinishedBeforeAsync(At(10), [], Ct);
        var retainer = await gate.BlockedByAsync(gate.Backend, retaining, Ct);
        var stopping = work.StopUserAsync(user, Ct);
        await gate.BlockedByAsync(retainer, stopping, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(retaining, stopping).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await retaining, await stopping).Should().Be((2, UserStopOutcome.Deleted));
        (await work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteFinishedBeforeAsync_ItemLockedByAnotherWrite_PassesOverItWithoutWaitingAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var config = await work.ConfigAsync("mira", Ct);
        var locked = await FinishedAsync(work, config, null);
        await FinishedAsync(work, config, null);
        await using var other = work.CreateDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync(Ct);
        await other.Database.ExecuteSqlAsync($"""SELECT 1 FROM "WorkItems" WHERE "Id" = {locked} FOR UPDATE""", Ct);

        var deleted = await work.Store.DeleteFinishedBeforeAsync(At(10), [], Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        deleted.Should().Be(1);
        (await work.ItemsAsync(Ct)).Should().ContainSingle().Which.Id.Should().Be(locked);
    }

    [Fact]
    public async Task ApplyAsync_FirstStarWhileTheOwnersDeletionHoldsThem_AnswersNullAndTheUserIsDeletedAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var asset = await work.AssetAsync(configs[0], "beach.jpg", Ct);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Deleting("StorageConfigs", configs[0]), Ct);

        var stopping = work.StopUserAsync(user, Ct);
        var stopper = await gate.BlockedByAsync(gate.Backend, stopping, Ct);
        var starring = work.ApplyAsync(user, asset, new InteractionChange(Starred: true, null, null), Ct);
        await gate.BlockedByAsync(stopper, starring, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(stopping, starring).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await stopping, await starring).Should().Be((UserStopOutcome.Deleted, null));
        (await work.UserExistsAsync(user, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task SetHiddenAsync_TwoNewRowsWhileTheirConfigsRemovalHoldsIt_AppliesNothingAndTheConfigIsDeletedAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        Guid[] assets = [await work.AssetAsync(configs[0], "beach.jpg", Ct), await work.AssetAsync(configs[0], "sunset.jpg", Ct)];
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Deleting("StorageConfigs", configs[0]), Ct);

        var removing = work.StopAsync(configs[0], StopAction.Remove, Ct);
        var remover = await gate.BlockedByAsync(gate.Backend, removing, Ct);
        var hiding = work.SetHiddenAsync(user, assets, Ct);
        await gate.BlockedByAsync(remover, hiding, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(removing, hiding).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await removing).Should().Be(StopOutcome.Removed);
        (await hiding).Should().BeEmpty();
        (await work.FindConfigAsync(configs[0], Ct)).Should().BeNull();
        (await work.InteractionsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task ApplyAsync_ExistingRowWhileItsConfigsRemovalHoldsIt_AnswersNullAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var asset = await work.AssetAsync(configs[0], "beach.jpg", Ct);
        await work.ApplyAsync(user, asset, new InteractionChange(null, Liked: true, null), Ct);
        await using var gate = await WriteGate.HoldingAsync(server, work.ConnectionString, Deleting("StorageConfigs", configs[0]), Ct);

        var removing = work.StopAsync(configs[0], StopAction.Remove, Ct);
        var remover = await gate.BlockedByAsync(gate.Backend, removing, Ct);
        var starring = work.ApplyAsync(user, asset, new InteractionChange(Starred: true, null, null), Ct);
        await gate.BlockedByAsync(remover, starring, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(removing, starring).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (await removing, await starring).Should().Be((StopOutcome.Removed, null));
        (await work.InteractionsAsync(Ct)).Should().BeEmpty();
    }
}
