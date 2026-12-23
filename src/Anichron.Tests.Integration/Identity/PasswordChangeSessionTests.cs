using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class PasswordChangeSessionTests(PostgresServer server) : IDisposable
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 9, 18, 0);
    private const string OldPassphrase = "old passphrase here";
    private const string NewPassphrase = "new passphrase here";

    private readonly Argon2PasswordHasher hasher = new();

    public void Dispose() => hasher.Dispose();

    [Fact]
    public async Task ChangePasswordAsync_AnotherSessionRefreshesWithItsOldToken_IsRefusedAndTheNewSessionStillRenewsAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        var userId = await SeedUserAsync(connectionString, ct);
        await SignInAsync(connectionString, userId, ct);
        var other = await SignInAsync(connectionString, userId, ct);

        string changed;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var stamp = await new EfUserRepository(db).FindSecurityStampAsync(userId, ct);
            var result = await AuthService(db).ChangePasswordAsync(new AccessToken(userId, stamp!.Value, Now), OldPassphrase, NewPassphrase, ct);
            changed = result.Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));
        }

        var otherRefused = await RefreshAsync(connectionString, other, ct);
        var changedRefused = await RefreshAsync(connectionString, changed, ct);

        Assert.Multiple(() =>
        {
            otherRefused.Should().Be(new RefreshTokenInvalid());
            changedRefused.Should().BeNull();
        });
    }

    private static async Task<IRefreshError?> RefreshAsync(string connectionString, string refreshToken, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        return (await TokenService(db).RefreshAsync(refreshToken, ct)).Match<IRefreshError?>(_ => null, error => error);
    }

    private async Task<Guid> SeedUserAsync(string connectionString, CancellationToken ct)
    {
        string passwordHash;
        using (var hashing = await hasher.ReserveAsync(ct))
            passwordHash = hashing.Hash(OldPassphrase);

        await using var db = PostgresServer.Context(connectionString);
        var user = new User
        {
            SecurityStamp = Guid.Empty,
            Id = Guid.NewGuid(),
            Username = "mira",
            Email = "mira@example.com",
            PasswordHash = passwordHash,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    private static async Task<string> SignInAsync(string connectionString, Guid userId, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var tokens = await TokenService(db).IssueAsync(user, ct);
        await db.SaveChangesAsync(ct);
        return tokens.RefreshToken;
    }

    private AuthService AuthService(AnichronDbContext db)
    {
        var validator = Substitute.For<IRegistrationValidator>();
        validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PasswordRejected?)null);
        return new AuthService(
            new EfUserRepository(db), new EfInviteRepository(db), db, Clock(), Guids(), hasher, validator,
            TokenService(db), new EfRefreshTokenRepository(db), new EfSignInFailures(db), Substitute.For<ILoginResponseFloor>());
    }

    private static TokenService TokenService(AnichronDbContext db) => new(
        new EfRefreshTokenRepository(db), Clock(), Guids(),
        Options.Create(new JwtSettings { AccessTokenMinutes = 1, RefreshTokenDays = 30 }),
        Substitute.For<IJwtFactory>());

    private static IClock Clock()
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);
        return clock;
    }

    private static IGuidFactory Guids()
    {
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ => Guid.NewGuid());
        return guids;
    }
}
