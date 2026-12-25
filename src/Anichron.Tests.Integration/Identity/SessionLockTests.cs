using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Anichron.Testing.Domain;
using Anichron.Testing.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class SessionLockTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 25, 9, 0);
    private static readonly Instant AfterTheWindow = Now + Duration.FromSeconds(60);
    private const string OldPassphrase = "old passphrase here";
    private const string NewPassphrase = "new passphrase here";

    private const string Rotations = """
        BEFORE UPDATE ON "RefreshTokens" FOR EACH ROW WHEN (OLD."ReplacedById" IS NULL AND NEW."ReplacedById" IS NOT NULL)
        """;
    private const string AccountSaves = """BEFORE UPDATE ON "Users" FOR EACH ROW""";
    private const string SessionInserts = """BEFORE INSERT ON "RefreshTokens" FOR EACH ROW""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ResetAsync_WhileARefreshIsHeldBeforeItsCommit_WaitsForItAndEndsItsSuccessorAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedMiraAsync(connectionString);
        var presented = await SignInAsync(connectionString, "mira");
        await using var gate = await WriteGate.HoldingAsync(server, connectionString, Rotations, Ct);

        var refreshing = RefreshAsync(connectionString, presented);
        var refresher = await gate.BlockedByAsync(gate.Backend, refreshing, Ct);
        var resetting = ResetAsync(connectionString, userId);
        await gate.BlockedByAsync(refresher, resetting, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(refreshing, resetting).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        var successor = Session(await refreshing);
        (await RefusalAsync(connectionString, successor)).Should().Be(new RefreshTokenInvalid());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshAsync_WhileAPasswordChangeIsHeldBeforeItsCommit_WaitsAndIsRefusedAndTheChangesSessionStillRenewsAsync(bool presentsTheJustRotatedToken)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedMiraAsync(connectionString);
        var presented = await SignInAsync(connectionString, "mira");
        if (presentsTheJustRotatedToken)
            Session(await RefreshAsync(connectionString, presented));
        await using var gate = await WriteGate.HoldingAsync(server, connectionString, AccountSaves, Ct);

        var changing = ChangePasswordAsync(connectionString, userId);
        var changer = await gate.BlockedByAsync(gate.Backend, changing, Ct);
        var refreshing = RefreshAsync(connectionString, presented);
        await gate.BlockedByAsync(changer, refreshing, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(changing, refreshing).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        var refused = Refusal(await refreshing);
        var changedRefused = await RefusalAsync(connectionString, await changing);
        Assert.Multiple(() =>
        {
            refused.Should().Be(new RefreshTokenInvalid());
            changedRefused.Should().BeNull();
        });
    }

    [Fact]
    public async Task LoginAsync_WithTheOldPassphraseWhileAResetIsHeldBeforeItsCommit_WaitsAndStartsNoSessionAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedMiraAsync(connectionString);
        await using var gate = await WriteGate.HoldingAsync(server, connectionString, AccountSaves, Ct);

        var resetting = ResetAsync(connectionString, userId);
        var resetter = await gate.BlockedByAsync(gate.Backend, resetting, Ct);
        var signingIn = LoginAsync(connectionString, "mira");
        await gate.BlockedByAsync(resetter, signingIn, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(resetting, signingIn).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        var answer = (await signingIn).Match<ILoginError?>(_ => null, error => error);
        await using var check = PostgresServer.Context(connectionString);
        var sessions = await check.RefreshTokens.CountAsync(Ct);
        Assert.Multiple(() =>
        {
            answer.Should().Be(new InvalidCredentials());
            sessions.Should().Be(0);
        });
    }

    [Fact]
    public async Task UpdateAsync_DisablingWhileASignInIsHeldAtItsInsert_WaitsForItAndEndsItsSessionForGoodAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var userId = await SeedMiraAsync(connectionString);
        await using var gate = await WriteGate.HoldingAsync(server, connectionString, SessionInserts, Ct);

        var signingIn = LoginAsync(connectionString, "mira");
        var signer = await gate.BlockedByAsync(gate.Backend, signingIn, Ct);
        var disabling = SetDisabledAsync(connectionString, userId, true);
        await gate.BlockedByAsync(signer, disabling, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(signingIn, disabling).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        var session = (await signingIn).Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));
        var refusedWhileDisabled = await RefusalAsync(connectionString, session);
        await SetDisabledAsync(connectionString, userId, false);
        var refusedOnceEnabled = await RefusalAsync(connectionString, session);
        Assert.Multiple(() =>
        {
            refusedWhileDisabled.Should().Be(new RefreshTokenInvalid());
            refusedOnceEnabled.Should().Be(new RefreshTokenInvalid());
        });
    }

    [Fact]
    public async Task RefreshAsync_AReplayedTokenWhileARotationIsHeldBeforeItsCommit_WaitsForItAndEndsItsSuccessorAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await SeedMiraAsync(connectionString);
        var replayed = await SignInAsync(connectionString, "mira");
        var current = Session(await RefreshAsync(connectionString, replayed));
        await using var gate = await WriteGate.HoldingAsync(server, connectionString, Rotations, Ct);

        var rotating = RefreshAsync(connectionString, current, AfterTheWindow);
        var rotator = await gate.BlockedByAsync(gate.Backend, rotating, Ct);
        var replaying = RefreshAsync(connectionString, replayed, AfterTheWindow);
        await gate.BlockedByAsync(rotator, replaying, Ct);
        await gate.OpenAsync(Ct);
        await Task.WhenAll(rotating, replaying).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        var successor = Session(await rotating);
        var replayRefused = Refusal(await replaying);
        var successorRefused = await RefusalAsync(connectionString, successor, AfterTheWindow);
        Assert.Multiple(() =>
        {
            replayRefused.Should().Be(new RefreshTokenInvalid());
            successorRefused.Should().Be(new RefreshTokenInvalid());
        });
    }

    [Fact]
    public async Task RefreshAsync_WithATokenWhoseRotationIsHeldBeforeItsCommit_WaitsForItAndRotatesItsSuccessorAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await SeedMiraAsync(connectionString);
        var presented = await SignInAsync(connectionString, "mira");

        await using var gate = await WriteGate.HoldingAsync(server, connectionString, Rotations, Ct);

        var first = RefreshAsync(connectionString, presented);
        var rotator = await gate.BlockedByAsync(gate.Backend, first, Ct);
        var second = RefreshAsync(connectionString, presented);
        await gate.BlockedByAsync(rotator, second, Ct);
        await gate.OpenAsync(Ct);
        var refreshes = await Task.WhenAll(first, second).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        await using var check = PostgresServer.Context(connectionString);
        var stored = await check.RefreshTokens.ToListAsync(Ct);
        Assert.Multiple(() =>
        {
            refreshes.Select(Refusal).Should().OnlyContain(refusal => refusal == null);
            stored.Should().HaveCount(3);
            stored.Where(t => t.RevokedAt is null).Should().ContainSingle().Which.ReplacedById.Should().BeNull();
            stored.Where(t => t.ReplacedById is not null).Select(t => t.ReplacedById).Should().OnlyHaveUniqueItems().And.HaveCount(2);
        });
    }

    private static string Session(ServiceResult<AuthTokens, IRefreshError> refreshed)
        => refreshed.Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));

    private static IRefreshError? Refusal(ServiceResult<AuthTokens, IRefreshError> refreshed)
        => refreshed.Match<IRefreshError?>(_ => null, error => error);

    private static async Task<IRefreshError?> RefusalAsync(string connectionString, string refreshToken, Instant? at = null)
        => Refusal(await RefreshAsync(connectionString, refreshToken, at));

    private static async Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(string connectionString, string refreshToken, Instant? at = null)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await TokenService(db, at).RefreshAsync(refreshToken, Ct);
    }

    private static async Task<ServiceResult<AuthTokens, ILoginError>> LoginAsync(string connectionString, string name)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await AuthService(db).LoginAsync(name, OldPassphrase, Ct);
    }

    private static async Task<string> SignInAsync(string connectionString, string name)
        => (await LoginAsync(connectionString, name)).Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));

    private static async Task<string> ChangePasswordAsync(string connectionString, Guid userId)
    {
        await using var db = PostgresServer.Context(connectionString);
        var (stamp, _, _) = (await new EfUserRepository(db).FindAccessAsync(userId, Ct))!.Value;
        var token = new AccessToken(userId, stamp, Now, IsAdmin: false, MustChangePassword: false);
        var changed = await AuthService(db).ChangePasswordAsync(token, OldPassphrase, NewPassphrase, Ct);
        return changed.Match(tokens => tokens.RefreshToken, error => throw new InvalidOperationException($"{error}"));
    }

    private static async Task<string?> ResetAsync(string connectionString, Guid userId)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await new PasswordResetService(
            new EfUserRepository(db), Clock(Now), Guids(), new PlainHasher(), new EfRefreshTokenRepository(db), new EfSignInFailures(db))
            .ResetAsync(userId, Ct);
    }

    private static async Task SetDisabledAsync(string connectionString, Guid userId, bool isDisabled)
    {
        await using var db = PostgresServer.Context(connectionString);
        var updated = await new AdminUserService(
            new EfUserRepository(db), Clock(Now), Guids(), new EfRefreshTokenRepository(db),
            Substitute.For<IPasswordResetService>(), Substitute.For<IUserStopper>())
            .UpdateAsync(Guid.NewGuid(), userId, isAdmin: null, isDisabled, Ct);
        updated.IsSuccess.Should().BeTrue();
    }

    private static async Task<Guid> SeedMiraAsync(string connectionString)
    {
        await using var db = PostgresServer.Context(connectionString);
        var user = TestUsers.New(id: Guid.NewGuid(), username: "mira", email: "mira@example.com", passwordHash: PlainHasher.HashOf(OldPassphrase));
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private static AuthService AuthService(AnichronDbContext db)
    {
        var validator = Substitute.For<IRegistrationValidator>();
        validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PasswordRejected?)null);
        return new AuthService(
            new EfUserRepository(db), new EfInviteRepository(db), db, Clock(Now), Guids(), new PlainHasher(), validator,
            TokenService(db), new EfRefreshTokenRepository(db), new EfSignInFailures(db), Substitute.For<ILoginResponseFloor>());
    }

    private static TokenService TokenService(AnichronDbContext db, Instant? at = null) => new(
        new EfUserRepository(db), new EfRefreshTokenRepository(db), Clock(at ?? Now), Guids(),
        Options.Create(new JwtSettings { AccessTokenMinutes = 1, RefreshTokenDays = 30 }),
        Substitute.For<IJwtFactory>());

    private static IClock Clock(Instant at)
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(at);
        return clock;
    }

    private static IGuidFactory Guids()
    {
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ => Guid.NewGuid());
        return guids;
    }

    /// <summary>Grants every reservation at once; a hash is its passphrase behind a prefix.</summary>
    private sealed class PlainHasher : IPasswordHasher, IPasswordHashing
    {
        internal static string HashOf(string password) => $"hash of {password}";

        public ValueTask<IPasswordHashing> ReserveAsync(CancellationToken ct) => ValueTask.FromResult<IPasswordHashing>(this);

        public string Hash(string password) => HashOf(password);

        public bool Verify(string password, string? storedHash) => storedHash == HashOf(password);

        public void Dispose()
        {
        }
    }
}
