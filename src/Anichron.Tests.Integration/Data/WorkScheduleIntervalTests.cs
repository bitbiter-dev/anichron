using Anichron.API.Infrastructure;
using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Anichron.Tests.Integration.Data;

public sealed class WorkScheduleIntervalTests(PostgresServer server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SetCrawlAsync(int hours)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);
        await db.WorkScheduleIntervals.Where(i => i.Kind == WorkKind.Crawl)
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.IntervalHours, hours), Ct);
    }

    [Fact]
    public async Task MigrateDatabase_SeedsEveryPeriodicKindAsync()
    {
        var connectionString = await server.CreateDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);

        await DatabaseStartupExtensions.MigrateDatabaseAsync(db, Ct);

        (await db.WorkScheduleIntervals.ToDictionaryAsync(i => i.Kind, i => i.IntervalHours, Ct))
            .Should().BeEquivalentTo(WorkPayloads.PeriodicIn(typeof(IWorkPayload).Assembly)
                .ToDictionary(WorkPayloads.KindOf, WorkPayloads.DefaultIntervalHoursOf));
    }

    [Fact]
    public async Task InsertMissing_KeepsAStoredIntervalAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);
        await db.WorkScheduleIntervals.Where(i => i.Kind == WorkKind.Crawl)
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.IntervalHours, 7), Ct);

        await new EfWorkScheduleIntervalRepository(db).InsertMissingAsync(Ct);

        (await db.WorkScheduleIntervals.SingleAsync(i => i.Kind == WorkKind.Crawl, Ct)).IntervalHours.Should().Be(7);
    }

    [Fact]
    public async Task InsertMissing_StoresTheDefaultOfAKindWithoutARowAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);
        await db.WorkScheduleIntervals.Where(i => i.Kind == WorkKind.Crawl).ExecuteDeleteAsync(Ct);

        await new EfWorkScheduleIntervalRepository(db).InsertMissingAsync(Ct);

        (await db.WorkScheduleIntervals.SingleAsync(i => i.Kind == WorkKind.Crawl, Ct)).IntervalHours.Should().Be(4);
    }

    [Theory]
    [InlineData(WorkScheduleInterval.MinHours)]
    [InlineData(WorkScheduleInterval.MaxHours)]
    public async Task IntervalWithinTheBounds_IsStoredAsync(int hours)
    {
        var set = () => SetCrawlAsync(hours);

        await set.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(WorkScheduleInterval.MinHours - 1)]
    [InlineData(WorkScheduleInterval.MaxHours + 1)]
    public async Task IntervalOutsideTheBounds_IsRejectedByTheCheckConstraintAsync(int hours)
    {
        var set = () => SetCrawlAsync(hours);

        (await set.Should().ThrowAsync<PostgresException>())
            .Which.ConstraintName.Should().Be(WorkScheduleIntervalNames.IntervalWithinBounds);
    }
}
