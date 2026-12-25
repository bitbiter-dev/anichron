using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class AccountChangeTests(PostgresServer server)
{
    private static readonly Guid FirstStamp = Guid.Parse("57a30000-0000-0000-0000-000000000001");
    private static readonly Guid SecondStamp = Guid.Parse("57a30000-0000-0000-0000-000000000002");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ChangeAccountAsync_WhileAnotherChangeHoldsTheUser_WaitsForItAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedUserAsync(connectionString);

        await using var first = PostgresServer.Context(connectionString);
        await new EfUserRepository(first).ChangeAccountAsync(userId, async (_, renew) =>
        {
            renew(FirstStamp);
            await using var second = await WithoutWaitingForLocksAsync(connectionString);
            var act = () => new EfUserRepository(second).ChangeAccountAsync(userId, (_, again) =>
            {
                again(SecondStamp);
                return Task.FromResult(true);
            }, Ct);

            (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.LockNotAvailable);
            return true;
        }, Ct);

        (await StampAsync(connectionString, userId)).Should().Be(FirstStamp);
    }

    [Fact]
    public async Task ChangeAccountAsync_AfterAnotherChangeCommits_StartsFromItsStampAndColumnsEvenWhenTheUserWasTrackedAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedUserAsync(connectionString);
        await using var later = PostgresServer.Context(connectionString);
        var tracked = await later.Users.SingleAsync(u => u.Id == userId, Ct);

        await using (var first = PostgresServer.Context(connectionString))
        {
            await new EfUserRepository(first).ChangeAccountAsync(userId, (user, renew) =>
            {
                user!.IsAdmin = true;
                renew(FirstStamp);
                return Task.FromResult(true);
            }, Ct);
        }

        var seen = await new EfUserRepository(later).ChangeAccountAsync(userId, (user, renew) =>
        {
            var before = (user!.SecurityStamp, user.IsAdmin);
            user.IsDisabled = true;
            renew(SecondStamp);
            return Task.FromResult(before);
        }, Ct);

        await using var check = PostgresServer.Context(connectionString);
        var saved = await check.Users.SingleAsync(u => u.Id == userId, Ct);
        Assert.Multiple(() =>
        {
            tracked.IsAdmin.Should().BeFalse("the context read the user before the first change");
            seen.Should().Be((FirstStamp, true));
            (saved.SecurityStamp, saved.IsAdmin, saved.IsDisabled).Should().Be((SecondStamp, true, true));
        });
    }

    [Fact]
    public async Task ChangeAccountAsync_UserGone_GivesTheChangeNoUserAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);

        var given = await new EfUserRepository(db).ChangeAccountAsync(Guid.NewGuid(), (user, _) => Task.FromResult(user), Ct);

        given.Should().BeNull();
    }

    [Fact]
    public async Task ChangeAccountAsync_GivesTheUserWithTheirStorageConfigsAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedUserAsync(connectionString);
        await using (var seed = PostgresServer.Context(connectionString))
        {
            seed.StorageConfigs.Add(new UserStorageConfig { Id = Guid.NewGuid(), UserId = userId, RootPath = "/data/originals/mira" });
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = PostgresServer.Context(connectionString);
        var configs = await new EfUserRepository(db).ChangeAccountAsync(userId, (user, _) => Task.FromResult(user!.StorageConfigs.Count), Ct);

        configs.Should().Be(1);
    }

    [Fact]
    public async Task SaveChangesAsync_ASettingLoadedBeforeAChangeCommits_SavesAndKeepsTheRenewalAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedUserAsync(connectionString);
        await using var settings = PostgresServer.Context(connectionString);
        var loaded = await settings.Users.SingleAsync(u => u.Id == userId, Ct);

        await using (var change = PostgresServer.Context(connectionString))
        {
            await new EfUserRepository(change).ChangeAccountAsync(userId, (_, renew) =>
            {
                renew(FirstStamp);
                return Task.FromResult(true);
            }, Ct);
        }

        loaded.Language = "de-CH";
        await settings.SaveChangesAsync(Ct);

        await using var check = PostgresServer.Context(connectionString);
        var saved = await check.Users.SingleAsync(u => u.Id == userId, Ct);
        (saved.Language, saved.SecurityStamp).Should().Be(("de-CH", FirstStamp));
    }

    [Fact]
    public async Task IssueAsync_WhileAChangeHoldsTheUser_StartsASessionWithoutWaitingAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedUserAsync(connectionString);

        await using var change = PostgresServer.Context(connectionString);
        await new EfUserRepository(change).ChangeAccountAsync(userId, async (_, renew) =>
        {
            renew(FirstStamp);
            await using var signIn = await WithoutWaitingForLocksAsync(connectionString);
            var user = await signIn.Users.AsNoTracking().SingleAsync(u => u.Id == userId, Ct);
            await TokenService(signIn).IssueAsync(user, Ct);
            await signIn.SaveChangesAsync(Ct);
            return true;
        }, Ct);

        await using var check = PostgresServer.Context(connectionString);
        (await check.RefreshTokens.CountAsync(t => t.UserId == userId, Ct)).Should().Be(1);
    }

    private static async Task<AnichronDbContext> WithoutWaitingForLocksAsync(string connectionString)
    {
        var db = PostgresServer.Context(connectionString);
        await db.Database.OpenConnectionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SET lock_timeout = '1ms'", Ct);
        return db;
    }

    private static async Task<Guid> StampAsync(string connectionString, Guid userId)
    {
        await using var db = PostgresServer.Context(connectionString);
        return (await new EfUserRepository(db).FindAccessAsync(userId, Ct))!.Value.SecurityStamp;
    }

    private static async Task<Guid> SeedUserAsync(string connectionString)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = TestUsers.New(id: Guid.NewGuid(), username: "mira", email: "mira@example.com", passwordHash: "hash");
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private static TokenService TokenService(AnichronDbContext db)
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Instant.FromUtc(2026, 12, 23, 9, 0));
        return new(
            new EfRefreshTokenRepository(db), clock, Substitute.For<IGuidFactory>(),
            Options.Create(new JwtSettings { AccessTokenMinutes = 15, RefreshTokenDays = 30 }),
            Substitute.For<IJwtFactory>());
    }
}
