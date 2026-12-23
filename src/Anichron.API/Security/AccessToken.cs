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
public sealed record AccessToken(Guid UserId, Guid Stamp, Instant ExpiresAt) : IBindableFromHttpContext<AccessToken>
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
            ? new AccessToken(userId, stamp, Instant.FromUnixTimeSeconds(expires))
            : null;
}

public interface IAccessTokenCheck
{
    /// <summary>Whether an access token carrying <paramref name="stamp"/> is still accepted for <paramref name="userId"/>.</summary>
    /// <param name="userId">The token's user.</param>
    /// <param name="stamp">The token's security stamp.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>False once the user is gone or the stamp was renewed.</returns>
    Task<bool> IsCurrentAsync(Guid userId, Guid stamp, CancellationToken ct);
}

public sealed class AccessTokenCheck(IUserRepository users) : IAccessTokenCheck
{
    public async Task<bool> IsCurrentAsync(Guid userId, Guid stamp, CancellationToken ct)
        => await users.FindSecurityStampAsync(userId, ct) == stamp;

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
            || !await check.IsCurrentAsync(token.UserId, token.Stamp, context.HttpContext.RequestAborted))
        {
            context.Fail("The access token is no longer current.");
        }
    }
}
