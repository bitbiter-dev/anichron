using Anichron.API.Security;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Security;

/// <summary>A signed-in caller: the token an endpoint takes, and the validated principal behind it.</summary>
internal static class SignedIn
{
    internal static readonly Guid Stamp = Guid.Parse("57a3b000-0000-0000-0000-000000000001");
    internal static readonly Instant ExpiresAt = Instant.FromUtc(2026, 12, 22, 20, 0);
    internal static readonly Instant ValidForever = Instant.FromUtc(2100, 1, 1, 0, 0);

    internal static AccessToken Token(Guid userId, Guid? stamp = null)
        => new(userId, stamp ?? Stamp, ExpiresAt, IsAdmin: false, MustChangePassword: false);

    internal static ClaimsPrincipal As(Guid userId, Guid? stamp = null, Instant? expiresAt = null)
        => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(AppClaimTypes.SecurityStamp, (stamp ?? Stamp).ToString()),
            new Claim(JwtRegisteredClaimNames.Exp, (expiresAt ?? ExpiresAt).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ], "Test"));
}
