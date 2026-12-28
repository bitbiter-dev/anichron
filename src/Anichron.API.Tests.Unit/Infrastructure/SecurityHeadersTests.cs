using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class SecurityHeadersTests(SecurityHeadersTests.ServedApp served) : IClassFixture<SecurityHeadersTests.ServedApp>
{
    public sealed class ServedApp : IAsyncLifetime
    {
        private WebApplication? app;

        internal HttpClient Client { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            var builder = ApiTestHost.CreateBuilder(Path.Combine(AppContext.BaseDirectory, "Infrastructure", "TestWebRoot"));
            builder.WebHost.UseTestServer();
            app = builder.Build();
            app.UseSecurityHeaders();
            app.UseUi();
            app.MapApiEndpoints();
            app.MapGet(OwnCacheControlPath, (HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "max-age=60";
                return Results.Ok();
            });
            await app.StartAsync(TestContext.Current.CancellationToken);
            Client = app.GetTestClient();
        }

        public async ValueTask DisposeAsync()
        {
            Client?.Dispose();
            if (app is not null)
                await app.DisposeAsync();
        }
    }

    private const string AppPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; "
        + "connect-src 'self'; worker-src 'self'; manifest-src 'self'; font-src 'self'; object-src 'none'; base-uri 'none'; "
        + "form-action 'self'; frame-ancestors 'none'; require-trusted-types-for 'script'";

    private const string AppPermissions =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";

    private const string StrictTransportSecurity = "max-age=31536000";

    private const string OwnCacheControlPath = "/api/v1/test-own-cache-control";

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string scheme = "http")
    {
        using var request = new HttpRequestMessage(method, $"{scheme}://localhost{path}");
        return await served.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static string Header(HttpResponseMessage response, string name)
        => response.Headers.Should().ContainKey(name).WhoseValue.Should().ContainSingle().Which;

    [Theory]
    [InlineData("GET", "/")]
    [InlineData("GET", "/login")]
    [InlineData("GET", "/index.html")]
    [InlineData("GET", "/assets/index-Bx7f3k9q.js")]
    [InlineData("GET", "/missing.js")]
    [InlineData("POST", "/login")]
    [InlineData("GET", "/apiary")]
    public async Task AppResponse_CarriesTheFullPolicyAsync(string method, string path)
    {
        using var response = await SendAsync(new HttpMethod(method), path);

        Header(response, "Content-Security-Policy").Should().Be(AppPolicy);
        Header(response, "Referrer-Policy").Should().Be("same-origin");
        Header(response, "X-Content-Type-Options").Should().Be("nosniff");
        Header(response, "Permissions-Policy").Should().Be(AppPermissions);
        response.Headers.Contains("Strict-Transport-Security").Should().BeFalse();
        response.Headers.Contains("Cross-Origin-Resource-Policy").Should().BeFalse();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/missing.js")]
    public async Task AppResponse_IsNotMadeUncacheableAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);

        (response.Headers.CacheControl?.NoStore).Should().NotBe(true);
    }

    [Theory]
    [InlineData("GET", "/api/v1/healthz")]
    [InlineData("GET", "/api/v1/nothing-here")]
    [InlineData("GET", "/api/v1/auth/login")]
    [InlineData("GET", "/api")]
    public async Task ApiResponse_CarriesNoSniffAndFrameAncestorsNoneAsync(string method, string path)
    {
        using var response = await SendAsync(new HttpMethod(method), path);

        Header(response, "Content-Security-Policy").Should().Be("frame-ancestors 'none'");
        Header(response, "X-Content-Type-Options").Should().Be("nosniff");
        response.Headers.Contains("Permissions-Policy").Should().BeFalse();
        response.Headers.Contains("Referrer-Policy").Should().BeFalse();
        response.Headers.Contains("Strict-Transport-Security").Should().BeFalse();
    }

    [Theory]
    [InlineData("GET", "/")]
    [InlineData("GET", "/missing.js")]
    [InlineData("GET", "/api/v1/healthz")]
    [InlineData("GET", "/api/v1/nothing-here")]
    public async Task HttpsResponse_CarriesStrictTransportSecurityAsync(string method, string path)
    {
        using var response = await SendAsync(new HttpMethod(method), path, "https");

        Header(response, "Strict-Transport-Security").Should().Be(StrictTransportSecurity);
    }

    [Theory]
    [InlineData("GET", "/api/v1/nothing-here")]
    [InlineData("POST", "/api/v1/auth/refresh")]
    [InlineData("POST", "/api/v1/auth/login")]
    [InlineData("GET", "/api")]
    public async Task ApiResponse_IsNeitherStoredNorReadableByAnotherSiteAsync(string method, string path)
    {
        using var response = await SendAsync(new HttpMethod(method), path);

        Header(response, "Cache-Control").Should().Be("no-store");
        Header(response, "Cross-Origin-Resource-Policy").Should().Be("same-site");
    }

    [Fact]
    public async Task ApiResponse_ThatSetsItsOwnCacheControl_KeepsItAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, OwnCacheControlPath);

        Header(response, "Cache-Control").Should().Be("max-age=60");
        Header(response, "Cross-Origin-Resource-Policy").Should().Be("same-site");
    }
}
