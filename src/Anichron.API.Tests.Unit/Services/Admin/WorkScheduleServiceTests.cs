using Anichron.API.Services.Admin;
using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Tests.Unit.Services.Admin;

public sealed class WorkScheduleServiceTests
{
    private readonly IWorkScheduleIntervalRepository intervals = Substitute.For<IWorkScheduleIntervalRepository>();
    private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WorkScheduleService Service => new(intervals, unitOfWork);

    [Fact]
    public async Task SetIntervalAsync_StoredKind_SetsAndSavesAsync()
    {
        intervals.SetAsync(WorkKind.Crawl, 28, Ct).Returns(true);

        var found = await Service.SetIntervalAsync(WorkKind.Crawl, 28, Ct);

        found.Should().BeTrue();
        Received.InOrder(() =>
        {
            _ = intervals.SetAsync(WorkKind.Crawl, 28, Ct);
            _ = unitOfWork.SaveChangesAsync(Ct);
        });
    }

    [Fact]
    public async Task SetIntervalAsync_KindWithoutAStoredInterval_SavesNothingAsync()
    {
        intervals.SetAsync(WorkKind.ProxySweep, 28, Ct).Returns(false);

        var found = await Service.SetIntervalAsync(WorkKind.ProxySweep, 28, Ct);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
