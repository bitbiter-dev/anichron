using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Work;

namespace Anichron.Tests.Integration.Work;

public sealed class StorageConfigStopTests(PostgresServer server)
{
    private static readonly Duration Lease = Duration.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => WorkDatabase.Start + Duration.FromSeconds(seconds);

    private sealed record Library(WorkDatabase Work, Guid Config);

    private async Task<Library> LibraryAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        return new Library(work, await work.ConfigAsync("mira", Ct));
    }

    private static async Task<WorkAttempt> RunningAsync(Library library)
    {
        await library.Work.EnqueueAsync(new ScopedPayload(library.Config), Ct);
        return (await library.Work.Store.ClaimAsync("worker", null, At(1), Lease, Ct))!.Attempt;
    }

    private static async Task<List<WorkItem>> ItemsOfAsync(Library library)
        => [.. (await library.Work.ItemsAsync(Ct)).Where(w => w.StorageConfigId == library.Config)];

    [Fact]
    public async Task EnqueueAsync_DisabledConfig_IsRefusedAsync()
    {
        var library = await LibraryAsync();
        await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        var enqueued = await library.Work.TryEnqueueAsync(new ScopedPayload(library.Config), Ct);

        enqueued.Should().BeNull();
        (await library.Work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task EnqueueAsync_ConfigGone_IsRefusedAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);

        var enqueued = await work.TryEnqueueAsync(new ScopedPayload(Guid.NewGuid()), Ct);

        enqueued.Should().BeNull();
        (await work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task EnqueueAsync_ConcurrentScopedRequestsForOneKey_ProduceOneQueuedItemAsync()
    {
        var library = await LibraryAsync();

        var ids = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(
            () => library.Work.TryEnqueueAsync(new CrawlPayload(library.Config), Ct), Ct)));

        var item = (await library.Work.ItemsAsync(Ct)).Should().ContainSingle().Which;
        ids.Should().AllSatisfy(enqueued => enqueued!.Id.Should().Be(item.Id));
    }

    [Fact]
    public async Task StopAsync_UnknownConfig_IsNotFoundAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);

        (await work.StopAsync(Guid.NewGuid(), StopAction.Disable, Ct)).Should().Be(StopOutcome.NotFound);
    }

    [Fact]
    public async Task StopAsync_DisableWithNothingRunning_DisablesAndCancelsWhatIsQueuedAsync()
    {
        var library = await LibraryAsync();
        await library.Work.EnqueueAsync(new ScopedPayload(library.Config), Ct);
        library.Work.Clock.Now = At(5);

        var outcome = await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        outcome.Should().Be(StopOutcome.Disabled);
        var config = (await library.Work.FindConfigAsync(library.Config, Ct))!;
        (config.IsDisabled, config.IsRemoving).Should().Be((true, false));
        (await ItemsOfAsync(library)).Should().ContainSingle()
            .Which.Should().Match<WorkItem>(w => w.Status == WorkItemStatus.Cancelled && w.FinishedAt == At(5));
    }

    [Fact]
    public async Task StopAsync_DisableWhileAnItemRuns_IsStoppingAndAsksTheItemToCancelAsync()
    {
        var library = await LibraryAsync();
        var running = await RunningAsync(library);
        var queued = await library.Work.EnqueueAsync(new ScopedPayload(library.Config), Ct);
        library.Work.Clock.Now = At(5);

        var outcome = await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        outcome.Should().Be(StopOutcome.Stopping);
        var item = await library.Work.ItemAsync(running.Id, Ct);
        (item.Status, item.CancelRequestedAt).Should().Be((WorkItemStatus.Running, At(5)));
        (await library.Work.ItemAsync(queued, Ct)).Status.Should().Be(WorkItemStatus.Cancelled);
        (await library.Work.FindConfigAsync(library.Config, Ct))!.IsDisabled.Should().BeTrue();
    }

    [Fact]
    public async Task StopAsync_StoppingConfig_IsRefusedButARepeatedRemoveIsStillStoppingAsync()
    {
        var library = await LibraryAsync();
        await RunningAsync(library);
        await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        (await library.Work.StopAsync(library.Config, StopAction.Disable, Ct)).Should().Be(StopOutcome.Refused);
        (await library.Work.StopAsync(library.Config, StopAction.Remove, Ct)).Should().Be(StopOutcome.Refused);
        (await library.Work.FindConfigAsync(library.Config, Ct))!.IsRemoving.Should().BeFalse();
    }

    [Fact]
    public async Task StopAsync_RemoveWithNothingRunning_DeletesTheConfigAndItsItemsAsync()
    {
        var library = await LibraryAsync();
        await library.Work.EnqueueAsync(new ScopedPayload(library.Config), Ct);
        var other = await library.Work.ConfigAsync("alice", Ct);
        await library.Work.EnqueueAsync(new ScopedPayload(other), Ct);

        var outcome = await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);

        outcome.Should().Be(StopOutcome.Removed);
        (await library.Work.FindConfigAsync(library.Config, Ct)).Should().BeNull();
        (await library.Work.ItemsAsync(Ct)).Should().ContainSingle().Which.StorageConfigId.Should().Be(other);
    }

    [Fact]
    public async Task StopAsync_RemoveWhileAnItemRuns_CompletesOnceItEndsAsync()
    {
        var library = await LibraryAsync();
        var running = await RunningAsync(library);

        var outcome = await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);
        var repeated = await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);
        var early = await library.Work.CompleteRemovalsAsync(null, Ct);
        await library.Work.Store.CancelAsync(running, new WorkProgress(0, null), null, At(9), Ct);
        var completed = await library.Work.CompleteRemovalsAsync(null, Ct);

        (outcome, repeated, early, completed).Should().Be((StopOutcome.Stopping, StopOutcome.Stopping, 0, 1));
        (await library.Work.FindConfigAsync(library.Config, Ct)).Should().BeNull();
        (await library.Work.ItemsAsync(Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task StopAsync_RepeatedRemoveAfterTheRunningItemEnded_RemovesAtOnceAsync()
    {
        var library = await LibraryAsync();
        var running = await RunningAsync(library);
        await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);
        await library.Work.Store.CancelAsync(running, new WorkProgress(0, null), null, At(9), Ct);

        (await library.Work.StopAsync(library.Config, StopAction.Remove, Ct)).Should().Be(StopOutcome.Removed);
        (await library.Work.FindConfigAsync(library.Config, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task EnableAsync_DisabledConfigWithNothingRunning_EnablesItAsync()
    {
        var library = await LibraryAsync();
        await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        (await library.Work.EnableAsync(library.Config, Ct)).Should().Be(EnableOutcome.Enabled);
        (await library.Work.FindConfigAsync(library.Config, Ct))!.IsDisabled.Should().BeFalse();
    }

    [Fact]
    public async Task EnableAsync_StoppingConfig_IsRefusedAsync()
    {
        var library = await LibraryAsync();
        await RunningAsync(library);
        await library.Work.StopAsync(library.Config, StopAction.Disable, Ct);

        (await library.Work.EnableAsync(library.Config, Ct)).Should().Be(EnableOutcome.Refused);
        (await library.Work.FindConfigAsync(library.Config, Ct))!.IsDisabled.Should().BeTrue();
    }

    [Fact]
    public async Task EnableAsync_ConfigBeingRemoved_IsRefusedAndStaysRemovingAsync()
    {
        var library = await LibraryAsync();
        await RunningAsync(library);
        await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);

        (await library.Work.EnableAsync(library.Config, Ct)).Should().Be(EnableOutcome.Refused);
        var config = (await library.Work.FindConfigAsync(library.Config, Ct))!;
        (config.IsDisabled, config.IsRemoving).Should().Be((true, true));
    }

    [Fact]
    public async Task EnableAsync_EnabledConfig_IsAlreadyEnabledAsync()
    {
        var library = await LibraryAsync();

        (await library.Work.EnableAsync(library.Config, Ct)).Should().Be(EnableOutcome.AlreadyEnabled);
    }

    [Fact]
    public async Task EnableAsync_GoneConfig_IsNotFoundAsync()
    {
        var library = await LibraryAsync();

        (await library.Work.EnableAsync(Guid.NewGuid(), Ct)).Should().Be(EnableOutcome.NotFound);
    }

    [Fact]
    public async Task CompleteAsync_RunningItemOfADeadWorker_CompletesAfterLeaseRecoveryAsync()
    {
        var library = await LibraryAsync();
        await RunningAsync(library);
        await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);

        await library.Work.Store.RecoverExpiredLeasesAsync(At(1) + Lease + Duration.FromSeconds(1), 3, Ct);

        (await library.Work.CompleteRemovalsAsync(null, Ct)).Should().Be(1);
        (await library.Work.FindConfigAsync(library.Config, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task CompleteAsync_ScopedToOneConfig_LeavesOtherRemovalsAndConfigsAloneAsync()
    {
        var library = await LibraryAsync();
        var other = await library.Work.ConfigAsync("alice", Ct);
        var kept = await library.Work.ConfigAsync("dora", Ct);
        await RunningAsync(library);
        await library.Work.EnqueueAsync(new ScopedPayload(other), Ct);
        await library.Work.Store.ClaimAsync("worker", null, At(2), Lease, Ct);
        await library.Work.StopAsync(library.Config, StopAction.Remove, Ct);
        await library.Work.StopAsync(other, StopAction.Remove, Ct);
        await library.Work.Store.RecoverExpiredLeasesAsync(At(2) + Lease + Duration.FromSeconds(1), 3, Ct);

        (await library.Work.CompleteRemovalsAsync(other, Ct)).Should().Be(1);

        (await library.Work.FindConfigAsync(library.Config, Ct)).Should().NotBeNull();
        (await library.Work.FindConfigAsync(other, Ct)).Should().BeNull();
        (await library.Work.FindConfigAsync(kept, Ct)).Should().NotBeNull();
    }

    [Fact]
    public async Task StopAsync_RacingEnqueues_LeaveNoQueuedItemOfTheConfigAsync()
    {
        var library = await LibraryAsync();

        var enqueues = Enumerable.Range(0, 20).Select(_ => Task.Run(
            () => library.Work.TryEnqueueAsync(new ScopedPayload(library.Config), Ct), Ct)).ToList();
        var stop = Task.Run(() => library.Work.StopAsync(library.Config, StopAction.Disable, Ct), Ct);
        await Task.WhenAll([.. enqueues, stop]);

        (await ItemsOfAsync(library)).Should().AllSatisfy(w => w.Status.Should().Be(WorkItemStatus.Cancelled));
    }

    [Fact]
    public async Task StopAsync_RacingClaims_LeaveEveryRunningItemOfTheConfigAskedToCancelAsync()
    {
        var library = await LibraryAsync();
        for (var n = 0; n < 5; n++)
            await library.Work.EnqueueAsync(new ScopedPayload(library.Config), Ct);

        var claims = Enumerable.Range(0, 5).Select(n => Task.Run(
            () => library.Work.Store.ClaimAsync($"worker-{n}", null, At(1), Lease, Ct), Ct)).ToList();
        var stop = Task.Run(() => library.Work.StopAsync(library.Config, StopAction.Disable, Ct), Ct);
        await Task.WhenAll([.. claims, stop]);

        var items = await ItemsOfAsync(library);
        items.Should().NotContain(w => w.Status == WorkItemStatus.Queued);
        items.Where(w => w.Status == WorkItemStatus.Running)
            .Should().AllSatisfy(w => w.CancelRequestedAt.Should().NotBeNull());
    }
}
