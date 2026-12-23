using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Time;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Work;

public sealed class LockOrderTests(PostgresServer server)
{
    private static readonly Duration Lease = Duration.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => WorkDatabase.Start + Duration.FromSeconds(seconds);

    private sealed record Race<TOutcome>(ClaimedWork? Claimed, TOutcome Outcome, WorkItem Running, WorkItem Queued);

    private async Task<Race<TOutcome>> RaceAClaimAsync<TOutcome>(
        WorkDatabase work, Guid config, Guid? requestedBy, Func<Task<TOutcome>> stop)
    {
        await using var gate = await WorkGate.HoldingClaimsAsync(server, work, Ct);
        var running = (await work.TryEnqueueAsync(new ScopedPayload(config), Ct, requestedBy))!.Id;
        await using var rival = work.CreateDbContext();
        await using var transaction = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync(
            $"""UPDATE "WorkItems" SET "Status" = 'Running', "Attempt" = 1 WHERE "Id" = {running}""", Ct);
        var queued = (await work.TryEnqueueAsync(new ScopedPayload(config), Ct, requestedBy))!.Id;

        var claiming = work.Store.ClaimAsync(WorkGate.Claimant, null, At(2), Lease, Ct);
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
        await using var gate = await WorkGate.HoldingInsertsAsync(server, work, Ct);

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
}
