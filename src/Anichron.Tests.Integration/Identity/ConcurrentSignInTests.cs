using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

public sealed class ConcurrentSignInTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 22, 12, 0);
    private const string RightPassphrase = "right passphrase";
    private const string StoredHash = "mira hash";

    [Fact]
    public async Task LoginAsync_ThirtyNineWrongTriesAtOnceThenTheRightOne_ChecksOnlyTheAllowedTriesAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        await SeedMiraAsync(connectionString, ct);
        var hasher = new CountingHasher();

        await Task.WhenAll(Enumerable.Range(0, 39).Select(_ => Task.Run(() => LoginAsync(connectionString, hasher, "wrong passphrase", ct), ct)));
        var right = await LoginAsync(connectionString, hasher, RightPassphrase, ct);

        Assert.Multiple(() =>
        {
            hasher.Verified.Should().Be(SignInTries.Allowed);
            right.Should().Be(new SignInCooldown(300));
        });
    }

    private static async Task<ILoginError?> LoginAsync(string connectionString, IPasswordHasher hasher, string passphrase, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var result = await AuthService(db, hasher).LoginAsync("mira", passphrase, ct);
        return result.Match<ILoginError?>(_ => null, error => error);
    }

    private static async Task SeedMiraAsync(string connectionString, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "mira", Email = "mira@example.com", PasswordHash = StoredHash });
        await db.SaveChangesAsync(ct);
    }

    private static AuthService AuthService(AnichronDbContext db, IPasswordHasher hasher)
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ => Guid.NewGuid());
        var tokens = new TokenService(
            new EfRefreshTokenRepository(db), clock, guids,
            Options.Create(new JwtSettings { AccessTokenMinutes = 1, RefreshTokenDays = 30 }),
            Substitute.For<IJwtFactory>());
        return new AuthService(
            new EfUserRepository(db), new EfInviteRepository(db), db, clock, guids, hasher,
            Substitute.For<IRegistrationValidator>(), tokens, new EfRefreshTokenRepository(db), new EfSignInFailures(db),
            Substitute.For<ILoginResponseFloor>());
    }

    /// <summary>Grants every reservation at once and counts the passphrases it checks; only mira's right one verifies.</summary>
    private sealed class CountingHasher : IPasswordHasher, IPasswordHashing
    {
        private int verified;

        internal int Verified => Volatile.Read(ref verified);

        public ValueTask<IPasswordHashing> ReserveAsync(CancellationToken ct) => ValueTask.FromResult<IPasswordHashing>(this);

        public string Hash(string password) => throw new NotSupportedException();

        public bool Verify(string password, string? storedHash)
        {
            Interlocked.Increment(ref verified);
            return password == RightPassphrase && storedHash == StoredHash;
        }

        public void Dispose()
        {
        }
    }
}
