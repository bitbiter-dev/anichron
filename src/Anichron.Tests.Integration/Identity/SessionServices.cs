using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Anichron.Tests.Integration.Identity;

/// <summary>The services that start and end sessions, on a real database at a fixed time.</summary>
/// <param name="db">The database, as one request holds it.</param>
/// <param name="at">What their clock reads.</param>
/// <param name="hasher">Checks and hashes the passphrases.</param>
internal sealed class SessionServices(AnichronDbContext db, Instant at, IPasswordHasher hasher)
{
    private readonly IClock clock = ClockAt(at);
    private readonly IGuidFactory guids = RandomGuids();
    private readonly EfUserRepository users = new(db);
    private readonly EfRefreshTokenRepository refreshTokens = new(db);
    private readonly EfSignInFailures failures = new(db);

    public IRegistrationValidator Validator { get; init; } = Accepting();

    public AuthService Auth => new(
        users, new EfInviteRepository(db), db, clock, guids, hasher, Validator, Tokens(db, at), refreshTokens, failures,
        Substitute.For<ILoginResponseFloor>());

    public AdminUserService AdminUsers => new(
        users, clock, guids, refreshTokens, Substitute.For<IPasswordResetService>(), Substitute.For<IUserStopper>());

    public PasswordResetService PasswordReset => new(users, clock, guids, hasher, refreshTokens, failures);

    public static TokenService Tokens(AnichronDbContext db, Instant at) => new(
        new EfUserRepository(db), new EfRefreshTokenRepository(db), ClockAt(at), RandomGuids(),
        Options.Create(new JwtSettings { AccessTokenMinutes = 1, RefreshTokenDays = 30 }),
        Substitute.For<IJwtFactory>());

    /// <summary>A validator that accepts every passphrase.</summary>
    /// <param name="whileValidating">What happens while it validates.</param>
    public static IRegistrationValidator Accepting(Func<Task>? whileValidating = null)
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

    private static IClock ClockAt(Instant at)
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(at);
        return clock;
    }

    private static IGuidFactory RandomGuids()
    {
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ => Guid.NewGuid());
        return guids;
    }
}
