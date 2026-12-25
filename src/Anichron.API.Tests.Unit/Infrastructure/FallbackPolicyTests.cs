using Anichron.API.Tests.Unit.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class FallbackPolicyTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        await using var app = await AuthenticatedTestApp.StartAsync(api => api.MapGet("/undeclared", () => Results.Ok()), _ => { });
        using var client = app.Client;
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RouteThatDeclaresNoRequirement_SignedOut_IsUnauthorizedAsync()
    {
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/v1/undeclared"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RouteThatDeclaresNoRequirement_SignedIn_IsServedAsync()
    {
        using var response = await SendAsync(AuthenticatedTestApp.Get("/api/v1/undeclared", UserId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RouteThatDeclaresNoRequirement_PasswordMustChange_IsAPasswordChangeRequiredProblemAsync()
    {
        var request = AuthenticatedTestApp.Get("/api/v1/undeclared", UserId);
        request.Headers.Add(AuthenticatedTestApp.MustChangeHeader, "true");

        using var response = await SendAsync(request);

        await ProblemAssertions.AssertProblemAsync(
            response, 403, "password_change_required", "Password change required before continuing.");
    }
}
