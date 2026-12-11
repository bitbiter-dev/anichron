using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Work;

namespace Anichron.Tests.Integration.Work;

public sealed class UserStopTests(PostgresServer server)
{
    private static readonly Duration Lease = Duration.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => WorkDatabase.Start + Duration.FromSeconds(seconds);

    private static async Task<WorkAttempt> RunningAsync(WorkDatabase work, Guid config)
    {
        await work.EnqueueAsync(new ScopedPayload(config), Ct);
        return (await work.Store.ClaimAsync("worker", null, At(1), Lease, Ct))!.Attempt;
    }

    [Fact]
    public async Task StopUserAsync_UnknownUser_IsNotFoundAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);

        (await work.StopUserAsync(Guid.NewGuid(), Ct)).Should().Be(UserStopOutcome.NotFound);
    }

    [Fact]
    public async Task StopUserAsync_ARunningItem_DisablesCancelsAndKeepsTheUserAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 2, Ct);
        var running = await RunningAsync(work, configs[0]);
        var queued = await work.EnqueueAsync(new ScopedPayload(configs[1]), Ct);
        work.Clock.Now = At(5);

        var outcome = await work.StopUserAsync(user, Ct);

        outcome.Should().Be(UserStopOutcome.Stopping);
        (await work.UserExistsAsync(user, Ct)).Should().BeTrue();
        foreach (var config in configs)
        {
            var found = (await work.FindConfigAsync(config, Ct))!;
            (found.IsDisabled, found.IsRemoving).Should().Be((true, false));
        }

        var item = await work.ItemAsync(running.Id, Ct);
        (item.Status, item.CancelRequestedAt).Should().Be((WorkItemStatus.Running, At(5)));
        (await work.ItemAsync(queued, Ct)).Status.Should().Be(WorkItemStatus.Cancelled);
    }

    [Fact]
    public async Task StopUserAsync_AgainOnceTheRunningItemEnded_DeletesTheUserWithItsConfigsAssetsAndItemsAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var (other, otherConfigs) = await work.UserWithConfigsAsync("alice", 1, Ct);
        await work.AssetAsync(configs[0], "a.jpg", Ct);
        await work.AssetAsync(otherConfigs[0], "b.jpg", Ct);
        var running = await RunningAsync(work, configs[0]);
        await work.StopUserAsync(user, Ct);
        await work.Store.CancelAsync(running, new WorkProgress(0, null), null, At(9), Ct);

        var outcome = await work.StopUserAsync(user, Ct);

        outcome.Should().Be(UserStopOutcome.Deleted);
        (await work.UserExistsAsync(user, Ct)).Should().BeFalse();
        (await work.FindConfigAsync(configs[0], Ct)).Should().BeNull();
        (await work.ItemsAsync(Ct)).Should().BeEmpty();
        (await work.AssetConfigsAsync(Ct)).Should().Equal(otherConfigs[0]);
        (await work.UserExistsAsync(other, Ct)).Should().BeTrue();
    }

    [Fact]
    public async Task StopUserAsync_NoWork_DeletesTheUserWithItsConfigsAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 2, Ct);
        var queued = await work.EnqueueAsync(new ScopedPayload(configs[0]), Ct);

        var outcome = await work.StopUserAsync(user, Ct);

        outcome.Should().Be(UserStopOutcome.Deleted);
        (await work.UserExistsAsync(user, Ct)).Should().BeFalse();
        foreach (var config in configs)
            (await work.FindConfigAsync(config, Ct)).Should().BeNull();
        (await work.ItemsAsync(Ct)).Should().NotContain(w => w.Id == queued);
    }

    [Fact]
    public async Task StopUserAsync_AConfigBeingRemovedWithNothingRunning_DoesNotBlockTheDeleteAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var (user, configs) = await work.UserWithConfigsAsync("mira", 1, Ct);
        var running = await RunningAsync(work, configs[0]);
        await work.StopAsync(configs[0], StopAction.Remove, Ct);
        await work.Store.CancelAsync(running, new WorkProgress(0, null), null, At(9), Ct);

        var outcome = await work.StopUserAsync(user, Ct);

        outcome.Should().Be(UserStopOutcome.Deleted);
        (await work.UserExistsAsync(user, Ct)).Should().BeFalse();
        (await work.FindConfigAsync(configs[0], Ct)).Should().BeNull();
    }
}
