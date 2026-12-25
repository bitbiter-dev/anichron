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
    /// caller to save; any other rotated token revokes every session of the user at once.
    /// </summary>
    /// <param name="userId">The signed-in caller.</param>
    /// <param name="rawToken">The refresh token.</param>
    /// <param name="ct">Cancels the read and the revocation.</param>
    Task RevokeAsync(Guid userId, string rawToken, CancellationToken ct);
}

public sealed class TokenService(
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
        => TryHashPresentedToken(rawToken) is { } tokenHash
            ? await RefreshAsync(tokenHash, retryALostRotation: true, ct)
            : new RefreshTokenInvalid();

    private async Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(
        string tokenHash, bool retryALostRotation, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();

        var stored = await tokens.FindByHashWithUserAsync(tokenHash, ct);

        if (stored is null or { RevokedAt: not null, ReplacedById: null })
            return new RefreshTokenInvalid();

        var rotating = stored.RevokedAt is { } revokedAt ? JustRotatedInto(stored, revokedAt, now) : stored;
        if (rotating is null)
            return await RevokeEverySessionAsync(stored.UserId, now, ct);

        if (stored.ExpiresAt <= now)
            return new RefreshTokenInvalid();

        if (stored.User.IsDisabled)
            return new AccountDisabled();

        var (successor, issued) = NewSession(stored.User);
        if (await tokens.RotateAsync(rotating.Id, successor, ct) == TokenRotation.Rotated)
            return issued;

        if (retryALostRotation && rotating == stored)
            return await RefreshAsync(tokenHash, retryALostRotation: false, ct);

        return await RevokeEverySessionAsync(stored.UserId, now, ct);
    }

    private static RefreshToken? JustRotatedInto(RefreshToken stored, Instant revokedAt, Instant now)
        => stored.ReplacedBy is { RevokedAt: null } successor && now - revokedAt <= JustRotatedWindow ? successor : null;

    private async Task<ServiceResult<AuthTokens, IRefreshError>> RevokeEverySessionAsync(Guid userId, Instant now, CancellationToken ct)
    {
        await tokens.RevokeAllActiveByUserIdAsync(userId, now, ct);
        return new RefreshTokenInvalid();
    }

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
        if (stored is null || stored.UserId != userId || stored is { RevokedAt: not null, ReplacedById: null })
            return;

        var now = clock.GetCurrentInstant();
        var ending = stored.RevokedAt is { } revokedAt ? JustRotatedInto(stored, revokedAt, now) : stored;
        if (ending is null)
        {
            await tokens.RevokeAllActiveByUserIdAsync(userId, now, ct);
            return;
        }

        Guid? next = ending.Id;
        while (next is { } id)
            next = await tokens.RevokeIfActiveAsync(id, now, ct);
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
