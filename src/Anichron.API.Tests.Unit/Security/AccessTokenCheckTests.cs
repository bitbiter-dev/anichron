using Anichron.API.Endpoints;
using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.API.Tests.Unit.Endpoints;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NSubstitute.ExceptionExtensions;
using System.Net;
using System.Net.Sockets;

namespace Anichron.API.Tests.Unit.Security;

public sealed class AccessTokenCheckTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid AssetId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid RenewedStamp = Guid.Parse("57a30000-0000-0000-0000-0000000000ff");
    private const string ContentHash = "0123456789abcdef";

    public enum Scheme
    {
        Bearer = 0,
        MediaCookie = 1,
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<JwtTestApp> StartAsync(Action<IServiceCollection>? configureServices = null)
    {
        var assets = Substitute.For<IMediaAssetReadRepository>();
        assets.FindOwnedProxyAsync(AssetId, UserId, ProxyType.Thumbnail, Arg.Any<CancellationToken>())
            .Returns(new OwnedProxy("01/thumbnail.jpg", ContentHash));
        var proxies = new FakeProxyStore();
        proxies.Files["01/thumbnail.jpg"] = [1, 2, 3];
        return JwtTestApp.StartAsync(
            api =>
            {
                api.MapProxyEndpoints();
                api.MapGet("/signed-in", () => Results.Ok()).RequireUser();
            },
            services =>
            {
                services.AddSingleton(assets);
                services.AddSingleton<IProxyStore>(proxies);
                configureServices?.Invoke(services);
            });
    }

    private static (Guid, bool, bool)? Row(Guid? stamp = null, bool isAdmin = false, bool mustChangePassword = false)
        => (stamp ?? SignedIn.Stamp, isAdmin, mustChangePassword);

    private static Task<HttpResponseMessage> SendAsync(JwtTestApp app, Scheme scheme, string token)
    {
        var request = scheme == Scheme.Bearer
            ? JwtTestApp.WithBearer(new HttpRequestMessage(HttpMethod.Get, "/api/v1/signed-in"), token)
            : JwtTestApp.WithMediaCookie(new HttpRequestMessage(HttpMethod.Get, $"/api/v1/proxies/{AssetId}/thumbnail?v={ContentHash}"), token);
        return app.Client.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData(Scheme.Bearer)]
    [InlineData(Scheme.MediaCookie)]
    public async Task ATokenWithTheCurrentStamp_IsAcceptedAsync(Scheme scheme)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(((Guid, bool, bool)?)null);
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(Row());

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(Scheme.Bearer, true, false, HttpStatusCode.OK)]
    [InlineData(Scheme.MediaCookie, true, false, HttpStatusCode.OK)]
    [InlineData(Scheme.Bearer, false, true, HttpStatusCode.Forbidden)]
    [InlineData(Scheme.MediaCookie, false, true, HttpStatusCode.Forbidden)]
    public async Task ATokenWhoseFlagsMatchTheRow_IsAuthenticatedOnOneReadAsync(
        Scheme scheme, bool isAdmin, bool mustChangePassword, HttpStatusCode status)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(Row(isAdmin: isAdmin, mustChangePassword: mustChangePassword));

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId, mustChangePassword, isAdmin: isAdmin));

        response.StatusCode.Should().Be(status);
        await app.Users.Received(1).FindAccessAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(Scheme.Bearer, true, false, false, false)]
    [InlineData(Scheme.Bearer, false, false, true, false)]
    [InlineData(Scheme.Bearer, false, true, false, false)]
    [InlineData(Scheme.Bearer, false, false, false, true)]
    [InlineData(Scheme.MediaCookie, true, false, false, false)]
    [InlineData(Scheme.MediaCookie, false, false, true, false)]
    [InlineData(Scheme.MediaCookie, false, true, false, false)]
    [InlineData(Scheme.MediaCookie, false, false, false, true)]
    public async Task ATokenWhoseFlagDiffersFromTheRow_IsUnauthorizedAsync(
        Scheme scheme, bool tokenIsAdmin, bool tokenMustChange, bool rowIsAdmin, bool rowMustChange)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(Row(isAdmin: rowIsAdmin, mustChangePassword: rowMustChange));

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId, tokenMustChange, isAdmin: tokenIsAdmin));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Scheme.Bearer)]
    [InlineData(Scheme.MediaCookie)]
    public async Task ATokenIssuedBeforeARenewal_IsUnauthorizedAsync(Scheme scheme)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(Row(RenewedStamp));

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Scheme.Bearer)]
    [InlineData(Scheme.MediaCookie)]
    public async Task ATokenOfADeletedUser_IsUnauthorizedAsync(Scheme scheme)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(((Guid, bool, bool)?)null);

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Scheme.Bearer)]
    [InlineData(Scheme.MediaCookie)]
    public async Task ATokenWithoutAStamp_IsUnauthorizedAsync(Scheme scheme)
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenWithout(UserId, "security_stamp"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(Scheme.Bearer)]
    [InlineData(Scheme.MediaCookie)]
    public async Task TheDatabaseUnreachableDuringTheCheck_IsServiceUnavailableAsync(Scheme scheme)
    {
        await using var app = await StartAsync();
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused)));

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId));

        await ProblemAssertions.AssertProblemAsync(
            response, 503, "service_unavailable", "The service is temporarily unavailable. Try again shortly.");
    }

    [Theory]
    [InlineData(Scheme.Bearer, true, HttpStatusCode.OK)]
    [InlineData(Scheme.Bearer, false, HttpStatusCode.Unauthorized)]
    [InlineData(Scheme.MediaCookie, true, HttpStatusCode.OK)]
    [InlineData(Scheme.MediaCookie, false, HttpStatusCode.Unauthorized)]
    public async Task AHandlerRegisteredLater_RunsOnlyForACurrentTokenAsync(Scheme scheme, bool current, HttpStatusCode status)
    {
        var handled = 0;
        await using var app = await StartAsync(services => services.ConfigureAll<JwtBearerOptions>(options =>
            options.Events.OnTokenValidated = _ =>
            {
                handled++;
                return Task.CompletedTask;
            }));
        app.Users.FindAccessAsync(UserId, Arg.Any<CancellationToken>()).Returns(Row(current ? SignedIn.Stamp : RenewedStamp));

        using var response = await SendAsync(app, scheme, JwtTestApp.TokenFor(UserId));

        response.StatusCode.Should().Be(status);
        handled.Should().Be(current ? 1 : 0);
    }

    [Fact]
    public async Task IsCurrentAsync_NoToken_ThrowsWithoutReadingTheRowAsync()
    {
        var users = Substitute.For<IUserRepository>();

        var check = () => new AccessTokenCheck(users).IsCurrentAsync(null!, Ct);

        await check.Should().ThrowAsync<ArgumentNullException>().WithParameterName("token");
        users.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task FailUnlessCurrentAsync_ARenewedStamp_FailsSayingTheTokenIsNoLongerCurrentAsync()
    {
        var check = Substitute.For<IAccessTokenCheck>();
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(check).BuildServiceProvider(),
        };
        var context = new TokenValidatedContext(
            http, new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
        {
            Principal = SignedIn.As(UserId),
        };

        await AccessTokenCheck.FailUnlessCurrentAsync(context);

        context.Result!.Failure!.Message.Should().Be("The access token is no longer current.");
    }
}
