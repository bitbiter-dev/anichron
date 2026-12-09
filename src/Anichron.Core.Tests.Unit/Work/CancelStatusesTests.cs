using Anichron.Core.Work;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class CancelStatusesTests
{
    [Fact]
    public void Of_AQueuedItemNowCancelled_IsCancelled()
        => CancelStatuses.Of(["Cancelled"]).Should().Be(CancelOutcome.Cancelled);

    [Fact]
    public void Of_ARunningItem_IsRequested()
        => CancelStatuses.Of(["Running"]).Should().Be(CancelOutcome.Requested);

    [Fact]
    public void Of_NoMatchedItem_IsNull()
        => CancelStatuses.Of([]).Should().BeNull();

    [Fact]
    public void Running_CountsOnlyTheItemsStillRunning()
        => CancelStatuses.Running(["Running", "Cancelled", "Running"]).Should().Be(2);
}
