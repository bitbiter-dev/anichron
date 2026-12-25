using Microsoft.AspNetCore.Hosting;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

/// <summary>The API's own pipeline, from <c>Program</c>, answering a caller that is not signed in.</summary>
public sealed class SignedOutPipelineTests
{
    private static async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        await using var factory = new ApiWebHost(web => web.UseEnvironment("Development"));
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
