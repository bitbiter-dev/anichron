using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkScheduleIntervalRepositoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetAsync_StoredKind_ChangesOnlyThatKindOnceSavedAsync()
    {
        await using var db = AnichronDbContexts.InMemory();
        db.WorkScheduleIntervals.AddRange(
            new WorkScheduleInterval { Kind = WorkKind.Crawl, IntervalHours = 4 },
            new WorkScheduleInterval { Kind = WorkKind.TokenCleanup, IntervalHours = 24 });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        var found = await new EfWorkScheduleIntervalRepository(db).SetAsync(WorkKind.Crawl, 28, Ct);
        await db.SaveChangesAsync(Ct);

        found.Should().BeTrue();
        db.ChangeTracker.Clear();
        (await db.WorkScheduleIntervals.ToDictionaryAsync(i => i.Kind, i => i.IntervalHours, Ct))
            .Should().Equal(new Dictionary<WorkKind, int> { [WorkKind.Crawl] = 28, [WorkKind.TokenCleanup] = 24 });
    }

    [Fact]
    public async Task SetAsync_KindWithoutARow_FindsNothingAndAddsNoneAsync()
    {
        await using var db = AnichronDbContexts.InMemory();
        db.WorkScheduleIntervals.Add(new WorkScheduleInterval { Kind = WorkKind.Crawl, IntervalHours = 4 });
        await db.SaveChangesAsync(Ct);

        var found = await new EfWorkScheduleIntervalRepository(db).SetAsync(WorkKind.ProxySweep, 28, Ct);
        await db.SaveChangesAsync(Ct);

        found.Should().BeFalse();
        (await db.WorkScheduleIntervals.Select(i => i.Kind).ToListAsync(Ct)).Should().Equal(WorkKind.Crawl);
    }
}
