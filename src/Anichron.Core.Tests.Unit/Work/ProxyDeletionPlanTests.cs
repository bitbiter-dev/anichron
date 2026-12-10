using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using NSubstitute;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class ProxyDeletionPlanTests
{
    private static readonly Guid SweepId = Guid.Parse("50000000-0000-0000-0000-000000000000");
    private static readonly Guid ConfigA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ConfigB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void ForAll_QueuesEachConfigOnceByIdThenUnscopedWithNoSelection()
        => ProxyDeletionPlan.ForAll(SweepId, [null, ConfigB, ConfigA, ConfigB]).Deletions.Should().Equal(
            new ProxyDeletionPayload(SweepId, ConfigA, null),
            new ProxyDeletionPayload(SweepId, ConfigB, null),
            new ProxyDeletionPayload(SweepId, null, null));

    [Fact]
    public void ForSelection_QueuesEachConfigsOrphansByConfigIdThenUnscoped()
    {
        var plan = ProxyDeletionPlan.ForSelection(SweepId,
        [
            new ProxyOrphanScope(Id(1), null),
            new ProxyOrphanScope(Id(2), ConfigB),
            new ProxyOrphanScope(Id(3), ConfigA),
            new ProxyOrphanScope(Id(4), null),
            new ProxyOrphanScope(Id(5), ConfigB),
        ]).Deletions;

        plan.Select(p => (p.SweepId, p.StorageConfigId)).Should().Equal((SweepId, ConfigA), (SweepId, ConfigB), (SweepId, null));
        plan.Select(p => p.OrphanIds).Should().BeEquivalentTo(
            [new[] { Id(3) }, [Id(2), Id(5)], [Id(1), Id(4)]], o => o.WithStrictOrdering());
    }

    // ==========================================================================
    // QueueAsync
    // ==========================================================================

    private static readonly Guid AdminId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly List<ProxyDeletionPayload> enqueued = [];

    public ProxyDeletionPlanTests()
        => queue.EnqueueAsync(Arg.Any<ProxyDeletionPayload>(), AdminId, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var payload = call.Arg<ProxyDeletionPayload>();
                if (payload.StorageConfigId == ConfigA)
                    return null;
                enqueued.Add(payload);
                return new Enqueued(Id(900 + enqueued.Count), Created: true);
            });

    private Task<IReadOnlyList<Guid>> QueueAsync(ProxyDeletionPlan plan)
        => plan.QueueAsync(queue, AdminId, TestContext.Current.CancellationToken);

    private static ProxyDeletionPlan Selecting(params (int Orphan, Guid? Config)[] orphans)
        => ProxyDeletionPlan.ForSelection(SweepId, orphans.Select(o => new ProxyOrphanScope(Id(o.Orphan), o.Config)));

    [Fact]
    public async Task QueueAsync_QueuesEachDeletionInPlanOrderAndReturnsTheirIdsAsync()
    {
        var plan = ProxyDeletionPlan.ForAll(SweepId, [null, ConfigB]);

        var queued = await QueueAsync(plan);

        enqueued.Should().Equal(new ProxyDeletionPayload(SweepId, ConfigB, null), new ProxyDeletionPayload(SweepId, null, null));
        queued.Should().Equal(Id(901), Id(902));
    }

    [Fact]
    public async Task QueueAsync_EmptyPlan_QueuesNothingAsync()
    {
        (await QueueAsync(ProxyDeletionPlan.ForAll(SweepId, []))).Should().BeEmpty();
        await queue.DidNotReceive().EnqueueAsync(Arg.Any<ProxyDeletionPayload>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task QueueAsync_AllWithARefusedConfigAndNoUnscoped_QueuesAnUnscopedDeletionAfterTheRestAsync()
    {
        var queued = await QueueAsync(ProxyDeletionPlan.ForAll(SweepId, [ConfigA, ConfigB]));

        enqueued.Should().Equal(new ProxyDeletionPayload(SweepId, ConfigB, null), new ProxyDeletionPayload(SweepId, null, null));
        queued.Should().Equal(Id(901), Id(902));
    }

    [Fact]
    public async Task QueueAsync_AllWithARefusedConfigAndAnUnscoped_QueuesTheUnscopedOnceAsync()
    {
        await QueueAsync(ProxyDeletionPlan.ForAll(SweepId, [ConfigA, null]));

        enqueued.Should().Equal(new ProxyDeletionPayload(SweepId, null, null));
    }

    [Fact]
    public async Task QueueAsync_SelectionWithARefusedConfigAndNoUnscoped_QueuesItsOrphansUnscopedAsync()
    {
        await QueueAsync(Selecting((1, ConfigA), (2, ConfigA), (3, ConfigB)));

        enqueued.Select(p => (p.SweepId, p.StorageConfigId)).Should().Equal((SweepId, ConfigB), (SweepId, null));
        enqueued.Select(p => p.OrphanIds).Should().BeEquivalentTo([new[] { Id(3) }, [Id(1), Id(2)]], o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task QueueAsync_SelectionWithARefusedConfigAndAnUnscoped_AddsItsOrphansToTheUnscopedAsync()
    {
        await QueueAsync(Selecting((1, ConfigA), (2, ConfigA), (3, null)));

        enqueued.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ProxyDeletionPayload(SweepId, null, [Id(1), Id(2), Id(3)]), o => o.WithStrictOrdering());
    }

    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
}
