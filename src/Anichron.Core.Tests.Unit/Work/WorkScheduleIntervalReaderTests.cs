using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkScheduleIntervalReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadAsync_SeededDatabase_HasEveryPeriodicKindAtItsSeededIntervalAsync()
    {
        await using var db = AnichronDbContexts.InMemory(freshModel: true);
        await db.Database.EnsureCreatedAsync(Ct);

        var intervals = await new EfWorkScheduleIntervalReader(db).ReadAsync(Ct);

        intervals.Should().BeEquivalentTo(new Dictionary<WorkKind, Duration>
        {
            [WorkKind.Crawl] = Duration.FromHours(4),
            [WorkKind.BurstDetection] = Duration.FromHours(4),
            [WorkKind.CompactPreview] = Duration.FromHours(4),
            [WorkKind.TokenCleanup] = Duration.FromHours(24),
            [WorkKind.WorkItemRetention] = Duration.FromHours(24),
        });
    }

    [Fact]
    public async Task ReadAsync_ChangedInterval_ReadsTheStoredValueAsync()
    {
        await using var db = AnichronDbContexts.InMemory();
        db.WorkScheduleIntervals.Add(new WorkScheduleInterval { Kind = WorkKind.Crawl, IntervalHours = 30 });
        await db.SaveChangesAsync(Ct);

        var intervals = await new EfWorkScheduleIntervalReader(db).ReadAsync(Ct);

        intervals.Should().Equal(new Dictionary<WorkKind, Duration> { [WorkKind.Crawl] = Duration.FromHours(30) });
    }
}
