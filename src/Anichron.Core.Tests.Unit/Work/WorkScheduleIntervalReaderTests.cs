using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkScheduleIntervalReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
