using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Anichron.Tests.Integration.Data;

public sealed class SeenDayTests(PostgresServer server)
{
    private static readonly LocalDate July14 = new(2026, 7, 14);
    private static readonly Instant Now = Instant.FromUtc(2026, 7, 14, 9, 0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(string ConnectionString, Guid UserId)> LibraryAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var user = TestUsers.New(id: Guid.NewGuid(), username: "mira", email: "mira@example.com", passwordHash: "hash");
        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(user);
        db.SeenDays.Add(new SeenDay { UserId = user.Id, Date = July14, SeenAt = Now });
        await db.SaveChangesAsync(Ct);
        return (connectionString, user.Id);
    }

    [Fact]
    public async Task SecondRowForTheSameUserAndDate_RaisesTheViolationTheWriterCatchesAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await using var db = PostgresServer.Context(connectionString);
        db.SeenDays.Add(new SeenDay { UserId = userId, Date = July14, SeenAt = Now.Plus(Duration.FromHours(1)) });

        var insert = () => db.SaveChangesAsync(Ct);

        (await insert.Should().ThrowAsync<DbUpdateException>())
            .Which.IsUniqueViolation(SeenDayKeyNames.OnePerUserAndDate).Should().BeTrue();
    }

    [Fact]
    public async Task DeletingTheUser_DeletesTheirSeenDaysAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await using var db = PostgresServer.Context(connectionString);

        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(Ct);

        (await db.SeenDays.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task ReadDay_FindsTheCallersSeenDateAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await using var db = PostgresServer.Context(connectionString);

        var day = await new EfFlashbackReader(db).ReadDayAsync(userId, July14, Ct);

        day.Seen.Should().BeTrue();
    }

    [Fact]
    public async Task ReadDay_TakesTheEarliestDay_AndNoneBeforeItAsync()
    {
        var (connectionString, userId) = await LibraryAsync();
        await using var db = PostgresServer.Context(connectionString);
        var reader = new EfFlashbackReader(db);

        var before = () => reader.ReadDayAsync(userId, IFlashbackReader.EarliestDay.PlusDays(-1), Ct);

        (await reader.ReadDayAsync(userId, IFlashbackReader.EarliestDay, Ct)).Seen.Should().BeFalse();
        (await before.Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.DatetimeFieldOverflow);
    }
}
