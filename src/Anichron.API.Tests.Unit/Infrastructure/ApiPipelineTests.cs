using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Endpoints;
using System.Net;
using System.Text;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ApiPipelineTests
{
    private const string Login = "/api/v1/auth/login";

    private static StringContent EmptyLogin() => new("{}", Encoding.UTF8, "application/json");

    [Fact]
    public async Task ACrossSiteRequest_IsRefusedBeforeItSpendsARateLimitPermitAsync()
    {
        await using var factory = ApiWebHost.WithUnreachableDatabase();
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
        await using var factory = ApiWebHost.WithUnreachableDatabase();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            Login, new ByteArrayContent(new byte[AppDefaults.RequestBody.MaxBytes + 1]), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertProblemAsync(
            response, 413, "request_body_too_large", "The request body is larger than the API takes.");
    }
}
