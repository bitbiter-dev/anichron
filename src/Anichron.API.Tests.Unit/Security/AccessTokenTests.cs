using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.API.Tests.Unit.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Net;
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

        token.Should().Be(new AccessToken(UserId, Guid.Parse("57a30000-0000-0000-0000-000000000009"), Instant.FromUnixTimeSeconds(1_800_000_000), IsAdmin: false, MustChangePassword: false));
    }

    [Theory]
    [InlineData("is_admin", "true", true, false)]
    [InlineData("must_change_password", "true", false, true)]
    [InlineData("is_admin", "True", false, false)]
    [InlineData("must_change_password", "false", false, false)]
    public void From_AFlagClaim_IsTrueOnlyWhenItSaysTrue(string claimType, string value, bool isAdmin, bool mustChangePassword)
    {
        var token = AccessToken.From(Without(claimType, value));

        token.Should().Be(new AccessToken(UserId, SignedIn.Stamp, SignedIn.ExpiresAt, isAdmin, mustChangePassword));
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

    private static Task<AuthenticatedTestApp> AppAnsweringItsCallerAsync()
        => AuthenticatedTestApp.StartAsync(
            routes =>
            {
                routes.MapGet("/signed-in", (AccessToken caller) => caller.ToString()).RequireUser();
                routes.MapGet("/anonymous", (AccessToken caller) => caller.ToString()).AllowAnonymous();
            },
            _ => { });

    [Fact]
    public async Task Parameter_SignedInRequest_IsTheCallersTokenAsync()
    {
        await using var app = await AppAnsweringItsCallerAsync();
        using var request = AuthenticatedTestApp.Get("/api/v1/signed-in", UserId);

        using var response = await app.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should().Be(new AccessToken(UserId, SignedIn.Stamp, SignedIn.ValidForever, IsAdmin: false, MustChangePassword: false).ToString());
    }

    [Fact]
    public async Task Parameter_RouteThatRequiresNoUser_IsAServerErrorNotABadRequestAsync()
    {
        await using var app = await AppAnsweringItsCallerAsync();

        using var response = await app.Client.GetAsync("/api/v1/anonymous", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Bind_NoReadableToken_SaysTheRouteDoesNotRequireAUserAsync()
    {
        var bind = async () => await BindAsync<AccessToken>(new DefaultHttpContext());

        await bind.Should().ThrowAsync<InvalidOperationException>().WithMessage("*does not require a user*");
    }

    private static ValueTask<T?> BindAsync<T>(HttpContext context) where T : class, IBindableFromHttpContext<T>
        => T.BindAsync(context, null!);
}
