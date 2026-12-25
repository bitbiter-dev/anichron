using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using System.Security.Claims;

namespace Anichron.API.Security;

/// <summary>What a validated access token says about its holder.</summary>
/// <param name="UserId">The signed-in user.</param>
/// <param name="Stamp">The user's security stamp when the token was issued.</param>
/// <param name="ExpiresAt">When the token expires.</param>
/// <param name="IsAdmin">Whether the token says its holder is an admin.</param>
/// <param name="MustChangePassword">Whether the token says its holder's password must change.</param>
public sealed record AccessToken(Guid UserId, Guid Stamp, Instant ExpiresAt, bool IsAdmin = false, bool MustChangePassword = false)
    : IBindableFromHttpContext<AccessToken>
{
    static ValueTask<AccessToken?> IBindableFromHttpContext<AccessToken>.BindAsync(HttpContext context, ParameterInfo parameter)
        => ValueTask.FromResult<AccessToken?>(
            From(context.User) ?? throw new InvalidOperationException("A route takes an access token but does not require a user."));

    /// <summary>The token behind <paramref name="principal"/>, or <see langword="null"/> when a claim is missing or unreadable.</summary>
    /// <param name="principal">An authenticated principal.</param>
    internal static AccessToken? From(ClaimsPrincipal? principal)
        => Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
           && Guid.TryParse(principal.FindFirstValue(AppClaimTypes.SecurityStamp), out var stamp)
           && long.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Exp), NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
            ? new AccessToken(
                userId,
                stamp,
                Instant.FromUnixTimeSeconds(expires),
                principal.HasClaim(AppClaimTypes.IsAdmin, "true"),
                principal.HasClaim(AppClaimTypes.MustChangePassword, "true"))
            : null;
}

public interface IAccessTokenCheck
{
    /// <summary>Whether <paramref name="token"/> is still accepted: its stamp and flags are its user's row's.</summary>
    /// <param name="token">The validated token.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>False once the user is gone, the stamp was renewed, or a flag differs from the row.</returns>
    Task<bool> IsCurrentAsync(AccessToken token, CancellationToken ct);
}

public sealed class AccessTokenCheck(IUserRepository users) : IAccessTokenCheck
{
    public async Task<bool> IsCurrentAsync(AccessToken token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(token);
        return await users.FindAccessAsync(token.UserId, ct) == new UserAccess(token.Stamp, token.IsAdmin, token.MustChangePassword);
    }

    /// <summary>A handler that fails a token that is not current, and runs <paramref name="next"/> only for a current one.</summary>
    /// <param name="next">The scheme's own handler.</param>
    internal static Func<TokenValidatedContext, Task> Before(Func<TokenValidatedContext, Task> next)
        => async context =>
        {
            await FailUnlessCurrentAsync(context);
            if (context.Result is null)
                await next(context);
        };

    /// <summary>Fails a validated token that is not current, so the request is answered as unauthenticated.</summary>
    /// <param name="context">The validated token's context.</param>
    internal static async Task FailUnlessCurrentAsync(TokenValidatedContext context)
    {
        var check = context.HttpContext.RequestServices.GetRequiredService<IAccessTokenCheck>();
        if (AccessToken.From(context.Principal) is not { } token
            || !await check.IsCurrentAsync(token, context.HttpContext.RequestAborted))
        {
            context.Fail("The access token is no longer current.");
        }
    }
}
