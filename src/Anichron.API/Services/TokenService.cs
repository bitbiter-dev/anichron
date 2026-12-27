using Anichron.API.Security;
using Anichron.API.Settings;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace Anichron.API.Services;

public interface ITokenService
{
    Task<AuthTokens> IssueAsync(User user, CancellationToken ct);
    Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(string rawToken, CancellationToken ct);

    /// <summary>
    /// Ends the session of <paramref name="rawToken"/> when it is <paramref name="userId"/>'s, as a refresh would treat it:
    /// an active token is marked revoked, a token rotated last within the window has its successor marked revoked, for the
    /// caller to save; a replayed token revokes every session of the user at once. Runs under the user's lock.
    /// </summary>
    /// <param name="userId">The signed-in caller.</param>
    /// <param name="rawToken">The refresh token.</param>
    /// <param name="ct">Cancels the read and the revocation.</param>
    Task RevokeAsync(Guid userId, string rawToken, CancellationToken ct);
}

public sealed class TokenService(
    IUserRepository users,
    IRefreshTokenRepository tokens,
    IClock clock,
    IGuidFactory guidFactory,
    IOptions<JwtSettings> options,
    IJwtFactory jwtFactory) : ITokenService
{
    private static Duration JustRotatedWindow => Duration.FromSeconds(30);

    private readonly JwtSettings settings = options.Value;

    public Task<AuthTokens> IssueAsync(User user, CancellationToken ct)
    {
        var (stored, issued) = NewSession(user);
        tokens.Add(stored);
        return Task.FromResult(issued);
    }

    public async Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(string rawToken, CancellationToken ct)
    {
        if (TryHashPresentedToken(rawToken) is not { } tokenHash || await tokens.FindUserIdByHashAsync(tokenHash, ct) is not { } userId)
            return new RefreshTokenInvalid();

        return await users.ChangeAccountAsync(userId, (user, _) => RefreshLockedAsync(user, tokenHash, ct), ct);
    }

    private async Task<ServiceResult<AuthTokens, IRefreshError>> RefreshLockedAsync(User? user, string tokenHash, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        if (user is null || await tokens.FindByHashAsync(tokenHash, ct) is not { } stored)
            return new RefreshTokenInvalid();

        var (live, replayed) = Presented(stored, now);
        if (replayed)
            await tokens.RevokeAllActiveByUserIdAsync(user.Id, now, ct);

        if (live is null || stored.ExpiresAt <= now)
            return new RefreshTokenInvalid();

        if (user.IsDisabled)
            return new AccountDisabled();

        var (successor, issued) = NewSession(user);
        tokens.Add(successor);
        live.RevokedAt = successor.CreatedAt;
        live.ReplacedById = successor.Id;
        return issued;
    }

    private static (RefreshToken? Live, bool Replayed) Presented(RefreshToken stored, Instant now)
        => stored switch
        {
            { RevokedAt: null } => (stored, false),
            { ReplacedById: null } or { ReplacedBy: { RevokedAt: not null, ReplacedById: null } } => (null, false),
            { ReplacedBy: { RevokedAt: null } successor } when now - stored.RevokedAt <= JustRotatedWindow => (successor, false),
            _ => (null, true),
        };

    private (RefreshToken Stored, AuthTokens Issued) NewSession(User user)
    {
        var rawToken = GenerateRefreshToken();
        var now = clock.GetCurrentInstant();

        var stored = new RefreshToken
        {
            Id = guidFactory.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(rawToken),
            CreatedAt = now,
            ExpiresAt = now.Plus(Duration.FromDays(settings.RefreshTokenDays)),
        };

        return (stored, new AuthTokens(jwtFactory.Create(user), rawToken, settings.AccessTokenLifetime, user));
    }

    public async Task RevokeAsync(Guid userId, string rawToken, CancellationToken ct)
    {
        if (TryHashPresentedToken(rawToken) is not { } tokenHash)
            return;
        var stored = await tokens.FindByHashAsync(tokenHash, ct);
        if (stored is null || stored.UserId != userId)
            return;

        var now = clock.GetCurrentInstant();
        var (live, replayed) = Presented(stored, now);
        if (replayed)
            await tokens.RevokeAllActiveByUserIdAsync(userId, now, ct);

        live?.RevokedAt = now;
    }

    private static string GenerateRefreshToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private static string HashToken(string rawToken)
        => HashTokenBytes(Convert.FromBase64String(rawToken));

    private static string? TryHashPresentedToken(string rawToken)
    {
        var bytes = new byte[rawToken.Length];
        return Convert.TryFromBase64String(rawToken, bytes, out var written) ? HashTokenBytes(bytes[..written]) : null;
    }

    private static string HashTokenBytes(byte[] tokenBytes)
        => Convert.ToBase64String(SHA256.HashData(tokenBytes));
}
