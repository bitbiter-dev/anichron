using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;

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
            refreshToken = (await TokenService(db).IssueAsync(user, Ct)).RefreshToken;
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = PostgresServer.Context(connectionString))
            await ApplyAsync(db, change, userId, issued);

        await using var check = PostgresServer.Context(connectionString);
        var refused = (await TokenService(check).RefreshAsync(refreshToken, Ct)).Match<IRefreshError?>(_ => null, error => error);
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
            var result = await AuthService(db).ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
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
        var validator = Validator(async () =>
        {
            await using var admin = PostgresServer.Context(connectionString);
            await ApplyAsync(admin, change, userId, issued);
            adminStamp = await new EfUserRepository(admin).FindSecurityStampAsync(userId, Ct);
        });

        IChangePasswordError? refused;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await AuthService(db, validator).ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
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
        var validator = Validator(async () =>
        {
            await using var admin = PostgresServer.Context(connectionString);
            await ApplyAsync(admin, Change.Reset, userId, issued);
            resetStamp = await new EfUserRepository(admin).FindSecurityStampAsync(userId, Ct);
        });

        IChangePasswordError? refused;
        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await AuthService(db, validator).ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct);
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

    [Fact]
    public async Task UpdateAsync_ARenewalCommitsWhileItRuns_ReappliesTheDisableOnTheReloadedUserAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (userId, issued) = await SeedUserAsync(connectionString);
        await using (var session = PostgresServer.Context(connectionString))
        {
            await TokenService(session).IssueAsync(await session.Users.SingleAsync(u => u.Id == userId, Ct), Ct);
            await session.SaveChangesAsync(Ct);
        }

        var renewedConcurrently = false;
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ =>
        {
            if (!renewedConcurrently)
            {
                renewedConcurrently = true;
                RenewElsewhere(connectionString, userId);
            }

            return Guid.NewGuid();
        });

        await using (var db = PostgresServer.Context(connectionString))
        {
            var result = await AdminUserService(db, guids).UpdateAsync(Guid.NewGuid(), userId, isAdmin: null, isDisabled: true, Ct);
            result.IsSuccess.Should().BeTrue();
        }

        await using var check = PostgresServer.Context(connectionString);
        var user = await check.Users.SingleAsync(u => u.Id == userId, Ct);
        var sessions = await check.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(Ct);
        var issuedIsCurrent = await IsCurrentAsync(connectionString, userId, issued);
        Assert.Multiple(() =>
        {
            renewedConcurrently.Should().BeTrue();
            user.IsDisabled.Should().BeTrue();
            issuedIsCurrent.Should().BeFalse();
            sessions.Should().ContainSingle().Which.RevokedAt.Should().Be(Now);
        });
    }

    private static void RenewElsewhere(string connectionString, Guid userId)
    {
        using var other = PostgresServer.Context(connectionString);
        other.Users.Single(u => u.Id == userId).RenewSecurityStamp(Guid.NewGuid());
        other.SaveChanges();
    }

    private async Task ApplyAsync(AnichronDbContext db, Change change, Guid userId, Guid issued)
    {
        switch (change)
        {
            case Change.Disable:
            case Change.Enable:
            case Change.Demote:
            case Change.Promote:
                var result = await AdminUserService(db, Guids()).UpdateAsync(
                    Guid.NewGuid(),
                    userId,
                    isAdmin: change is Change.Demote or Change.Promote ? change == Change.Promote : null,
                    isDisabled: change is Change.Disable or Change.Enable ? change == Change.Disable : null,
                    Ct);
                result.IsSuccess.Should().BeTrue();
                break;
            case Change.Reset:
                (await PasswordResetService(db).ResetAsync(userId, Ct)).Should().NotBeNull();
                break;
            case Change.ChangePassword:
                (await AuthService(db).ChangePasswordAsync(Token(userId, issued), OldPassphrase, NewPassphrase, Ct)).IsSuccess.Should().BeTrue();
                break;
            case Change.SignOut:
                await AuthService(db).SignOutAsync(userId, null, Ct);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }
    }

    private static AccessToken Token(Guid userId, Guid stamp) => new(userId, stamp, Now + Duration.FromMinutes(15));

    private static async Task<bool> IsCurrentAsync(string connectionString, Guid userId, Guid stamp)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await new AccessTokenCheck(new EfUserRepository(db)).IsCurrentAsync(userId, stamp, Ct);
    }

    private async Task<(Guid UserId, Guid Stamp)> SeedUserAsync(string connectionString, bool isAdmin = false, bool isDisabled = false)
    {
        string passwordHash;
        using (var hashing = await hasher.ReserveAsync(Ct))
            passwordHash = hashing.Hash(OldPassphrase);

        await using var db = PostgresServer.Context(connectionString);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "mira",
            Email = "mira@example.com",
            PasswordHash = passwordHash,
            IsAdmin = isAdmin,
            IsDisabled = isDisabled,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        user.SecurityStamp.Should().NotBeEmpty("the database gives every new user a stamp");
        return (user.Id, user.SecurityStamp);
    }

    private static IRegistrationValidator Validator(Func<Task>? whileValidating = null)
    {
        var validator = Substitute.For<IRegistrationValidator>();
        validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            if (whileValidating is not null)
                await whileValidating();
            return null;
        });
        return validator;
    }

    private AuthService AuthService(AnichronDbContext db, IRegistrationValidator? validator = null)
        => new(
            new EfUserRepository(db), new EfInviteRepository(db), db, Clock(), Guids(), hasher, validator ?? Validator(),
            TokenService(db), new EfRefreshTokenRepository(db), new EfSignInFailures(db), Substitute.For<ILoginResponseFloor>());

    private static AdminUserService AdminUserService(AnichronDbContext db, IGuidFactory guids)
        => new(
            new EfUserRepository(db), db, Clock(), guids, new EfRefreshTokenRepository(db),
            Substitute.For<IPasswordResetService>(), Substitute.For<IUserStopper>());

    private PasswordResetService PasswordResetService(AnichronDbContext db)
        => new(new EfUserRepository(db), db, Clock(), Guids(), hasher, new EfRefreshTokenRepository(db), new EfSignInFailures(db));

    private static TokenService TokenService(AnichronDbContext db) => new(
        new EfRefreshTokenRepository(db), Clock(), Guids(),
        Options.Create(new JwtSettings { AccessTokenMinutes = 15, RefreshTokenDays = 30 }),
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
