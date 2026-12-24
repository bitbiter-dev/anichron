using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Domain;
using Anichron.Testing.Time;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Data;

public sealed class LibraryVisitTests(PostgresServer server)
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(string ConnectionString, Guid UserId)> LibraryAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var user = TestUsers.New(id: Guid.NewGuid(), username: "mira", email: "mira@example.com", passwordHash: "hash");
        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return (connectionString, user.Id);
    }

    private static async Task MarkAsync(string connectionString, Guid userId, LibraryList list, DateTimeOffset at)
    {
        await using var timeline = new Timeline();
        timeline.Clock.SetUtcNow(at);
        await using var db = PostgresServer.Context(connectionString);
        await new EfLibraryVisitWriter(db, timeline.Clock).MarkVisitedAsync(userId, list, Ct);
    }

    private static async Task<List<LibraryVisit>> StoredAsync(string connectionString)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await db.LibraryVisits.OrderBy(v => v.List).ToListAsync(Ct);
    }

    [Fact]
    public async Task MarkVisitedAsync_FirstVisit_StoresTheListAndNowAsync()
    {
        var (connectionString, userId) = await LibraryAsync();

        await MarkAsync(connectionString, userId, LibraryList.Undated, Monday);

        (await StoredAsync(connectionString)).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new LibraryVisit { UserId = userId, List = LibraryList.Undated, VisitedAt = Instant.FromDateTimeOffset(Monday) });
    }

    [Fact]
    public async Task MarkVisitedAsync_AgainLater_MovesTheVisitToNowAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await MarkAsync(connectionString, userId, LibraryList.Removed, Monday);

        await MarkAsync(connectionString, userId, LibraryList.Removed, Monday.AddHours(3));

        (await StoredAsync(connectionString)).Should().ContainSingle()
            .Which.VisitedAt.Should().Be(Instant.FromDateTimeOffset(Monday.AddHours(3)));
    }

    [Fact]
    public async Task MarkVisitedAsync_EachList_KeepsItsOwnRowAsync()
    {
        var (connectionString, userId) = await LibraryAsync();

        await MarkAsync(connectionString, userId, LibraryList.Removed, Monday);
        await MarkAsync(connectionString, userId, LibraryList.Undated, Monday.AddHours(1));

        (await StoredAsync(connectionString)).Select(v => (v.List, v.VisitedAt)).Should().Equal(
            (LibraryList.Removed, Instant.FromDateTimeOffset(Monday)),
            (LibraryList.Undated, Instant.FromDateTimeOffset(Monday.AddHours(1))));
    }

    [Fact]
    public async Task MarkVisitedAsync_TwoDevicesAtOnce_BothSucceedWithOneRowAsync()
    {
        var (connectionString, userId) = await LibraryAsync();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(minute =>
            MarkAsync(connectionString, userId, LibraryList.Undated, Monday.AddMinutes(minute))));

        (await StoredAsync(connectionString)).Should().ContainSingle().Which.List.Should().Be(LibraryList.Undated);
    }

    [Fact]
    public async Task MarkVisitedAsync_StoresTheListByNameAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await MarkAsync(connectionString, userId, LibraryList.Removed, Monday);

        await using var db = PostgresServer.Context(connectionString);
        var names = await db.Database.SqlQuery<string>($"""SELECT "List" AS "Value" FROM "LibraryVisits" """).ToListAsync(Ct);

        names.Should().Equal("Removed");
    }

    [Fact]
    public async Task DeletingTheUser_DeletesTheirVisitsAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await MarkAsync(connectionString, userId, LibraryList.Removed, Monday);
        await using var db = PostgresServer.Context(connectionString);

        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(Ct);

        (await db.LibraryVisits.CountAsync(Ct)).Should().Be(0);
    }
}
