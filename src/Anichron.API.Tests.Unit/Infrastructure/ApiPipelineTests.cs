using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Endpoints;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Text;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ApiPipelineTests
{
    private const string Login = "/api/v1/auth/login";

    private static WebApplicationFactory<AuthService> Factory()
        => new WebApplicationFactory<AuthService>().WithWebHostBuilder(web => web
            .UseSetting("Jwt:Secret", "api-pipeline-test-secret-at-least-32-bytes")
            .UseSetting("POSTGRES_CONNECTION:HOST", "unreachable.invalid")
            .UseSetting("POSTGRES_CONNECTION:DBNAME", "anichron")
            .UseSetting("POSTGRES_CONNECTION:USER", "anichron")
            .UseSetting("POSTGRES_CONNECTION:PASSWORD", "anichron"));

    private static StringContent EmptyLogin() => new("{}", Encoding.UTF8, "application/json");

    [Fact]
    public async Task ACrossSiteRequest_IsRefusedBeforeItSpendsARateLimitPermitAsync()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var refused = new List<HttpStatusCode>();
        for (var i = 0; i <= AppDefaults.RateLimit.Sensitive.PermitLimit; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Login) { Content = EmptyLogin() };
            request.Headers.Add("Sec-Fetch-Site", "cross-site");
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            refused.Add(response.StatusCode);
        }

        using var own = await client.PostAsync(Login, EmptyLogin(), TestContext.Current.CancellationToken);

        refused.Should().AllBeEquivalentTo(HttpStatusCode.Forbidden);
        own.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ABodyOverTheLimit_IsTooLargeAsync()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            Login, new ByteArrayContent(new byte[AppDefaults.RequestBody.MaxBytes + 1]), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertProblemAsync(
            response, 413, "request_body_too_large", "The request body is larger than the API takes.");
    }
}
