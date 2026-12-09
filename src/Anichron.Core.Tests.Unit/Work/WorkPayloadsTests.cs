using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkPayloadsTests
{
    [Fact]
    public void PeriodicKinds_AreTheKindsWhosePayloadIsPeriodic()
        => WorkPayloads.PeriodicKinds().Should().BeEquivalentTo(
            [WorkKind.TokenCleanup, WorkKind.WorkItemRetention, WorkKind.Crawl, WorkKind.BurstDetection, WorkKind.CompactPreview]);

    [Fact]
    public void DefaultIntervals_PairEachPeriodicKindWithItsPayloadsDefault()
        => WorkPayloads.DefaultIntervals().Should().BeEquivalentTo(
        [
            (WorkKind.TokenCleanup, 24),
            (WorkKind.WorkItemRetention, 24),
            (WorkKind.Crawl, 4),
            (WorkKind.BurstDetection, 4),
            (WorkKind.CompactPreview, 4),
        ]);

    [Fact]
    public void SingleOf_IsThePayloadOfTheKindsOneSchedule()
        => WorkPayloads.SingleOf(typeof(TokenCleanupPayload)).Should().Be(new TokenCleanupPayload());
}
