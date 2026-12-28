using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Identity;

public sealed class AccessTokenRevocationTests(PostgresServer server) : IDisposable
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 22, 18, 0);
    private const string OldPassphrase = "old passphrase here";
    private const string NewPassphrase = "new passphrase here";

    private readonly Argon2PasswordHasher hasher = new();

    public void Dispose() => hasher.Dispose();

    public enum Change
    {
        Disable = 0,
        Enable = 1,
        Demote = 2,
        Promote = 3,
        Reset = 4,
        ChangePassword = 5,
        SignOut = 6,
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Change.Disable)]
    [InlineData(Change.Enable)]
    [InlineData(Change.Demote)]
    [InlineData(Change.Promote)]
    [InlineData(Change.Reset)]
    [InlineData(Change.ChangePassword)]
    [InlineData(Change.SignOut)]
    public async Task AnAccountChange_RefusesEveryAccessTokenIssuedBeforeItAsync(Change change)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(
            connectionString, isAdmin: change == Change.Demote, isDisabled: change == Change.Enable);

        await using (var db = PostgresServer.Context(connectionString))
            await ApplyAsync(db, change, userId, issued);

        (await IsCurrentAsync(connectionString, userId, issued)).Should().BeFalse();
    }

    [Theory]
    [InlineData(Change.Disable)]
    [InlineData(Change.Reset)]
    public async Task AnAccountChange_RefusesARefreshWithATokenIssuedBeforeItAsync(Change change)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(connectionString);
        string refreshToken;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var user = await db.Users.SingleAsync(u => u.Id == userId, Ct);
            refreshToken = (await SessionServices.Tokens(db, Now).IssueAsync(user, Ct)).RefreshToken;
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = PostgresServer.Context(connectionString))
            await ApplyAsync(db, change, userId, issued);

        await using var check = PostgresServer.Context(connectionString);
        var refused = (await SessionServices.Tokens(check, Now).RefreshAsync(refreshToken, Ct)).Match<IRefreshError?>(_ => null, error => error);
        refused.Should().Be(new RefreshTokenInvalid());
    }

    [Fact]
    public async Task ChangePasswordAsync_TheSessionItReturns_IsCurrentAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(connectionString);

        Guid renewed;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await Services(db).Auth.ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
            renewed = result.Match(tokens => tokens.User.SecurityStamp, error => throw new InvalidOperationException($"{error}"));
        }

        (await IsCurrentAsync(connectionString, userId, renewed)).Should().BeTrue();
    }

    [Theory]
    [InlineData(Change.Disable)]
    [InlineData(Change.Demote)]
    public async Task ChangePasswordAsync_AnAdminChangeCommitsWhileItRuns_IsRefusedAndTheAdminChangeStandsAsync(Change change)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(connectionString, isAdmin: true);
        Guid? adminStamp = null;
        var validator = SessionServices.Accepting(async () =>
        {
            await using var admin = PostgresServer.Context(connectionString);
            await ApplyAsync(admin, change, userId, issued);
            adminStamp = (await new EfUserRepository(admin).FindAccessAsync(userId, Ct))?.SecurityStamp;
        });

        IChangePasswordError? refused;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await Services(db, validator).Auth.ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
            refused = result.Match<IChangePasswordError?>(_ => null, error => error);
        }

        await using var check = PostgresServer.Context(connectionString);
        var user = await check.Users.SingleAsync(u => u.Id == userId, Ct);
        bool oldStillVerifies;
        using (var hashing = await hasher.ReserveAsync(Ct))
            oldStillVerifies = hashing.Verify(OldPassphrase, user.PasswordHash);
        Assert.Multiple(() =>
        {
            refused.Should().Be(new AccessTokenStale());
            user.SecurityStamp.Should().Be(adminStamp!.Value);
            user.IsAdmin.Should().Be(change != Change.Demote);
            user.IsDisabled.Should().Be(change == Change.Disable);
            oldStillVerifies.Should().BeTrue();
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_AResetCommitsWhileItRuns_IsRefusedAndThePasswordMustStillChangeAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(connectionString);
        Guid? resetStamp = null;
        var validator = SessionServices.Accepting(async () =>
        {
            await using var admin = PostgresServer.Context(connectionString);
            await ApplyAsync(admin, Change.Reset, userId, issued);
            resetStamp = (await new EfUserRepository(admin).FindAccessAsync(userId, Ct))?.SecurityStamp;
        });

        IChangePasswordError? refused;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await Services(db, validator).Auth.ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
            refused = result.Match<IChangePasswordError?>(_ => null, error => error);
        }

        await using var check = PostgresServer.Context(connectionString);
        var user = await check.Users.SingleAsync(u => u.Id == userId, Ct);
        Assert.Multiple(() =>
        {
            refused.Should().Be(new AccessTokenStale());
            user.MustChangePassword.Should().BeTrue();
            user.SecurityStamp.Should().Be(resetStamp!.Value);
        });
    }

    private async Task ApplyAsync(AnichronDbContext db, Change change, Guid userId, Guid issued)
    {
        switch (change)
        {
            case Change.Disable:
            case Change.Enable:
            case Change.Demote:
            case Change.Promote:
                var result = await Services(db).AdminUsers.UpdateAsync(
                    Guid.NewGuid(),
                    userId,
                    isAdmin: change is Change.Demote or Change.Promote ? change == Change.Promote : null,
                    isDisabled: change is Change.Disable or Change.Enable ? change == Change.Disable : null,
                    Ct);
                result.IsSuccess.Should().BeTrue();
                break;
            case Change.Reset:
                (await Services(db).PasswordReset.ResetAsync(userId, Ct)).Should().NotBeNull();
                break;
            case Change.ChangePassword:
                (await Services(db).Auth.ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct)).IsSuccess.Should().BeTrue();
                break;
            case Change.SignOut:
                await Services(db).Auth.SignOutAsync(userId, null, Ct);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    private static AccessToken Token(Guid userId, Guid stamp) => new(userId, stamp, Now + Duration.FromMinutes(15), IsAdmin: false, MustChangePassword: false);

    private static async Task<bool> IsCurrentAsync(string connectionString, Guid userId, Guid stamp)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await new AccessTokenCheck(new EfUserRepository(db)).IsCurrentAsync(Token(userId, stamp), Ct);
    }

    private async Task<(Guid UserId, Guid Stamp)> SeedUserAsync(string connectionString, bool isAdmin = false, bool isDisabled = false)
    {
        string passwordHash;
        using (var hashing = await hasher.ReserveAsync(Ct))
            passwordHash = hashing.Hash(OldPassphrase);

        await using var db = PostgresServer.Context(connectionString);
        var user = TestUsers.New(
            id: Guid.NewGuid(),
            username: "mira",
            email: "mira@example.com",
            passwordHash: passwordHash,
            isAdmin: isAdmin,
            isDisabled: isDisabled);
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        user.SecurityStamp.Should().NotBeEmpty("the database gives every new user a stamp");
        return (user.Id, user.SecurityStamp);
    }

    private SessionServices Services(AnichronDbContext db, IRegistrationValidator? validator = null)
        => new(db, Now, hasher) { Validator = validator ?? SessionServices.Accepting() };
}
