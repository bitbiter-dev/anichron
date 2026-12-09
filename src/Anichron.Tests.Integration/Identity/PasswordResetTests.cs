using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class PasswordResetTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 9, 12, 0);

    [Fact]
    public async Task ResetAsync_RevokesTheSessionsClearsTheLockoutAndStoresAHashThatVerifiesAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        var userId = await SeedLockedOutUserWithASessionAsync(connectionString, ct);
        var hasher = new Argon2PasswordHasher();
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);

        string? temporaryPassword;
        await using (var db = PostgresServer.Context(connectionString))
        {
            temporaryPassword = await new PasswordResetService(
                new EfUserRepository(db), db, clock, hasher, new EfRefreshTokenRepository(db), new LockoutService(db))
                .ResetAsync(userId, ct);
        }

        await using var check = PostgresServer.Context(connectionString);
        var user = await check.Users.SingleAsync(ct);
        var session = await check.RefreshTokens.SingleAsync(ct);
        Assert.Multiple(() =>
        {
            hasher.Verify(temporaryPassword!, user.PasswordHash).Should().BeTrue();
            user.MustChangePassword.Should().BeTrue();
            user.FailedLoginAttempts.Should().Be(0);
            user.LockedUntil.Should().BeNull();
            session.RevokedAt.Should().Be(Now);
        });
    }

    private static async Task<Guid> SeedLockedOutUserWithASessionAsync(string connectionString, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "mira",
            Email = "mira@example.com",
            PasswordHash = "hash",
            FailedLoginAttempts = 9,
            LockedUntil = Now + Duration.FromHours(1),
        };
        db.Users.Add(user);
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = "lost-device",
            CreatedAt = Now - Duration.FromDays(1),
            ExpiresAt = Now + Duration.FromDays(13),
        });
        await db.SaveChangesAsync(ct);
        return user.Id;
    }
}
