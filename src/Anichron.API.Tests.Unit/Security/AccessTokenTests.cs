using Anichron.API.Security;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Security;

public sealed class AccessTokenTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private static ClaimsPrincipal Without(string claimType, string? replacement = null)
    {
        var claims = SignedIn.As(UserId).Claims.Where(claim => claim.Type != claimType).ToList();
        if (replacement is not null)
            claims.Add(new Claim(claimType, replacement));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public void From_EveryClaim_ReadsTheUserTheStampAndTheExpiry()
    {
        var token = AccessToken.From(SignedIn.As(UserId, Guid.Parse("57a30000-0000-0000-0000-000000000009"), Instant.FromUnixTimeSeconds(1_800_000_000)));

        token.Should().Be(new AccessToken(UserId, Guid.Parse("57a30000-0000-0000-0000-000000000009"), Instant.FromUnixTimeSeconds(1_800_000_000)));
    }

    [Theory]
    [InlineData(ClaimTypes.NameIdentifier, null)]
    [InlineData(ClaimTypes.NameIdentifier, "not-a-guid")]
    [InlineData("security_stamp", null)]
    [InlineData("security_stamp", "not-a-guid")]
    [InlineData("exp", null)]
    [InlineData("exp", "soon")]
    [InlineData("exp", "-1800000000")]
    [InlineData("exp", " 1800000000")]
    public void From_AMissingOrUnreadableClaim_IsNull(string claimType, string? replacement)
        => AccessToken.From(Without(claimType, replacement)).Should().BeNull();

    [Fact]
    public void From_NoPrincipal_IsNull()
        => AccessToken.From(null).Should().BeNull();
}
