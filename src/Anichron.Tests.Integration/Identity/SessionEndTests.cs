using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Identity;

public sealed class SessionEndTests(PostgresServer server) : IDisposable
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
            var access = await new EfUserRepository(db).FindAccessAsync(userId, ct);
            var result = await new SessionServices(db, Now, hasher).Auth.ChangePasswordAsync(new AccessToken(userId, access!.Value.SecurityStamp, Now, IsAdmin: false, MustChangePassword: false), OldPassphrase, NewPassphrase, ct);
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

    [Theory]
    [InlineData(10, false)]
    [InlineData(31, true)]
    public async Task SignOutAsync_WithARotatedToken_EndsItsSuccessorAndOnlyOutsideTheWindowEveryOtherSessionAsync(int secondsLater, bool otherEnded)
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        var userId = await SeedUserAsync(connectionString, ct);
        var rotated = await SignInAsync(connectionString, userId, ct);
        var other = await SignInAsync(connectionString, userId, ct);
        var successor = await RefreshedAsync(connectionString, rotated, ct);
        var later = Now + Duration.FromSeconds(secondsLater);

        await using (var db = PostgresServer.Context(connectionString))
            await new SessionServices(db, later, hasher).Auth.SignOutAsync(userId, rotated, ct);

        var successorRefused = await RefreshAsync(connectionString, successor, ct, later);
        var otherRefused = await RefreshAsync(connectionString, other, ct, later);

        Assert.Multiple(() =>
        {
            successorRefused.Should().Be(new RefreshTokenInvalid());
            otherRefused.Should().Be(otherEnded ? new RefreshTokenInvalid() : null);
        });
    }

    private static async Task<IRefreshError?> RefreshAsync(string connectionString, string refreshToken, CancellationToken ct, Instant? at = null)
    {
        await using var db = PostgresServer.Context(connectionString);
        return (await SessionServices.Tokens(db, at ?? Now).RefreshAsync(refreshToken, ct)).Match<IRefreshError?>(_ => null, error => error);
    }

    private static async Task<string> RefreshedAsync(string connectionString, string refreshToken, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        return (await SessionServices.Tokens(db, Now).RefreshAsync(refreshToken, ct)).Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));
    }

    private async Task<Guid> SeedUserAsync(string connectionString, CancellationToken ct)
    {
        string passwordHash;
        using (var hashing = await hasher.ReserveAsync(ct))
            passwordHash = hashing.Hash(OldPassphrase);

        await using var db = PostgresServer.Context(connectionString);
        var user = TestUsers.New(
            id: Guid.NewGuid(),
            username: "mira",
            email: "mira@example.com",
            passwordHash: passwordHash);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return user.Id;
    }

    private static async Task<string> SignInAsync(string connectionString, Guid userId, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var tokens = await SessionServices.Tokens(db, Now).IssueAsync(user, ct);
        await db.SaveChangesAsync(ct);
        return tokens.RefreshToken;
    }
}
