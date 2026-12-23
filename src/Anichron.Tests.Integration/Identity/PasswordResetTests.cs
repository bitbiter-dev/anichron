using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.Core;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class PasswordResetTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 9, 12, 0);

    [Fact]
    public async Task ResetAsync_RevokesTheSessionsClearsTheWrongTriesAndStoresAHashThatVerifiesAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        var userId = await SeedUserWithASessionAsync(connectionString, ct);
        await using (var db = PostgresServer.Context(connectionString))
        {
            foreach (var name in new[] { "mira", "mira@example.com", "alice" })
            {
                for (var i = 0; i < 10; i++)
                    await new EfSignInFailures(db).RecordAsync(name, Now, ct);
            }
        }

        using var hasher = new Argon2PasswordHasher();
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);

        string? temporaryPassword;
        await using (var db = PostgresServer.Context(connectionString))
        {
            temporaryPassword = await new PasswordResetService(
                new EfUserRepository(db), clock, Substitute.For<IGuidFactory>(), hasher, new EfRefreshTokenRepository(db), new EfSignInFailures(db))
                .ResetAsync(userId, ct);
        }

        await using var check = PostgresServer.Context(connectionString);
        var user = await check.Users.SingleAsync(ct);
        var session = await check.RefreshTokens.SingleAsync(ct);
        var signInFailures = new EfSignInFailures(check);
        var counts = new[]
        {
            (await signInFailures.RecordAsync("mira", Now, ct)).Failures,
            (await signInFailures.RecordAsync("mira@example.com", Now, ct)).Failures,
            (await signInFailures.RecordAsync("alice", Now, ct)).Failures,
        };
        bool verifies;
        using (var hashing = await hasher.ReserveAsync(ct))
            verifies = hashing.Verify(temporaryPassword!, user.PasswordHash);
        Assert.Multiple(() =>
        {
            verifies.Should().BeTrue();
            user.MustChangePassword.Should().BeTrue();
            counts.Should().Equal(1, 1, 11);
            session.RevokedAt.Should().Be(Now);
        });
    }

    private static async Task<Guid> SeedUserWithASessionAsync(string connectionString, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = new User
        {
            SecurityStamp = Guid.Empty,
            Id = Guid.NewGuid(),
            Username = "mira",
            Email = "mira@example.com",
            PasswordHash = "hash",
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
