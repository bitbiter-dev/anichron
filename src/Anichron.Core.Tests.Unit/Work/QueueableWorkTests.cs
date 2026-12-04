using Anichron.Core.Domain;
using Anichron.Core.Work;
using NSubstitute;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class QueueableWorkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ==========================================================================
    // Kinds
    // ==========================================================================

    [Fact]
    public void Kinds_AreTheThreeQueueableWorkKinds()
        => new QueueableWork().Kinds.Should().BeEquivalentTo(
            new HashSet<WorkKind> { WorkKind.Crawl, WorkKind.BurstDetection, WorkKind.CompactPreview });

    // ==========================================================================
    // EnqueueAsync
    // ==========================================================================

    [Fact]
    public async Task EnqueueAsync_CrawlKind_EnqueuesCrawlPayloadAsync()
    {
        var configId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var requestedBy = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var itemId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var queue = Substitute.For<IWorkQueue>();
        queue.EnqueueAsync(new CrawlPayload(configId), requestedBy, Ct)
            .Returns(new Enqueued(itemId, Created: true));

        var result = await new QueueableWork().EnqueueAsync(queue, WorkKind.Crawl, configId, requestedBy, Ct);

        result.Should().Be(new Enqueued(itemId, Created: true));
        await queue.Received(1).EnqueueAsync(new CrawlPayload(configId), requestedBy, Ct);
    }

    [Fact]
    public async Task EnqueueAsync_BurstDetectionKind_EnqueuesBurstDetectionPayloadAsync()
    {
        var configId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var requestedBy = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        var itemId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var queue = Substitute.For<IWorkQueue>();
        queue.EnqueueAsync(new BurstDetectionPayload(configId), requestedBy, Ct)
            .Returns(new Enqueued(itemId, Created: true));

        var result = await new QueueableWork().EnqueueAsync(queue, WorkKind.BurstDetection, configId, requestedBy, Ct);

        result.Should().Be(new Enqueued(itemId, Created: true));
        await queue.Received(1).EnqueueAsync(new BurstDetectionPayload(configId), requestedBy, Ct);
    }

    [Fact]
    public async Task EnqueueAsync_CompactPreviewKind_EnqueuesCompactPreviewPayloadAsync()
    {
        var configId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var requestedBy = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
        var itemId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var queue = Substitute.For<IWorkQueue>();
        queue.EnqueueAsync(new CompactPreviewPayload(configId, null), requestedBy, Ct)
            .Returns(new Enqueued(itemId, Created: true));

        var result = await new QueueableWork().EnqueueAsync(queue, WorkKind.CompactPreview, configId, requestedBy, Ct);

        result.Should().Be(new Enqueued(itemId, Created: true));
        await queue.Received(1).EnqueueAsync(new CompactPreviewPayload(configId, null), requestedBy, Ct);
    }

    [Fact]
    public async Task EnqueueAsync_KindNotQueueable_ThrowsAndQueuesNothingAsync()
    {
        var queue = Substitute.For<IWorkQueue>();

        var act = () => new QueueableWork().EnqueueAsync(queue, WorkKind.ProxySweep, Guid.NewGuid(), Guid.NewGuid(), Ct);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        queue.ReceivedCalls().Should().BeEmpty();
    }
}
