using Anichron.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

/// <summary>The API's own pipeline, from <c>Program</c>, answering a caller that is not signed in.</summary>
[Collection(ProgramHosts.Name)]
public sealed class SignedOutPipelineTests
{
    private static WebApplicationFactory<AuthService> Factory()
        => new WebApplicationFactory<AuthService>().WithWebHostBuilder(web => web
            .UseEnvironment("Development")
            .UseSetting("Jwt:Secret", "signed-out-pipeline-test-secret-at-least-32-bytes")
            .UseSetting("POSTGRES_CONNECTION:HOST", "unreachable.invalid")
            .UseSetting("POSTGRES_CONNECTION:DBNAME", "anichron")
            .UseSetting("POSTGRES_CONNECTION:USER", "anichron")
            .UseSetting("POSTGRES_CONNECTION:PASSWORD", "anichron"));

    private static async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task TheDevelopmentOpenApiDocument_IsServedAsync()
        => (await SendAsync(HttpMethod.Get, "/openapi/v1.json")).Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task ASignedInRoute_IsUnauthorizedAsync()
        => (await SendAsync(HttpMethod.Get, "/api/v1/users/me")).Should().Be(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task APathNoRouteMatches_IsNotFoundAsync()
        => (await SendAsync(HttpMethod.Post, "/not-a-page")).Should().Be(HttpStatusCode.NotFound);

    [Fact]
    public async Task AKnownRouteWithTheWrongMethod_IsMethodNotAllowedAsync()
        => (await SendAsync(HttpMethod.Get, "/api/v1/auth/login")).Should().Be(HttpStatusCode.MethodNotAllowed);

    [Fact]
    public async Task ASignInBodyThatIsNotJson_IsAnUnsupportedMediaTypeAsync()
        => (await SendAsync(HttpMethod.Post, "/api/v1/auth/login", new StringContent("mira")))
            .Should().Be(HttpStatusCode.UnsupportedMediaType);
}
