using Anichron.API.Endpoints;
using Anichron.API.Endpoints.Admin;
using Anichron.API.Infrastructure;
using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class RequestRefusalsTests
{
    private const string TooLarge = "The request body is larger than the API takes.";
    private const string CrossSite = "The API takes no request from another site's page.";
    private const string AllowedOrigin = "https://ui.example.com";

    private static async Task<WebApplication> StartAsync(
        string? allowedOrigins = null, IHttpMaxRequestBodySizeFeature? bodySizeFeature = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Cors:AllowedOrigins"] = allowedOrigins });
        builder.Services.AddApiProblems().AddApiJson().AddCorsPolicy(builder.Configuration);
        var app = builder.Build();
        if (bodySizeFeature is not null)
        {
            app.Use((context, next) =>
            {
                context.Features.Set(bodySizeFeature);
                return next(context);
            });
        }

        app.UseApiProblems();
        app.UseRequestRefusals();
        app.MapPost("/api/v1/purges", (PurgeRequest request) => request.AssetIds.Count);
        app.MapPost("/api/v1/interactions", (PatchInteractionsRequest request) => request.AssetIds.Count);
        app.MapPost("/api/v1/deletions", (ProxyDeletionRequest request) => request.OrphanIds!.Count);
        app.MapPost("/api/v1/unread", () => "ok");
        app.MapPost("/elsewhere", () => "ok");
        app.MapGet("/api/v1/body-limit", (HttpContext context) => context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static List<Guid> Ids(int count)
        => [.. Enumerable.Range(1, count).Select(n => Guid.Parse($"ffffffff-ffff-ffff-ffff-{n:D12}"))];

    private static Task<HttpResponseMessage> PostBytesAsync(WebApplication app, string path, int length)
        => app.GetTestClient().PostAsync(path, new ByteArrayContent(new byte[length]), TestContext.Current.CancellationToken);

    private static async Task<HttpResponseMessage> SendFromAsync(WebApplication app, string path, string? site, string? origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (site is not null)
            request.Headers.Add("Sec-Fetch-Site", site);
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        return await app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);
    }

    // ==========================================================================
    // The body limit
    // ==========================================================================

    private static object LargestBody(string path) => path switch
    {
        "/api/v1/purges" => new PurgeRequest(Ids(MediaEndpoints.MaxPurgedAssets)),
        "/api/v1/interactions" => new PatchInteractionsRequest(Ids(MediaEndpoints.MaxInteractedAssets), Hidden: false),
        _ => new ProxyDeletionRequest(Ids(ProxySweepEndpoints.MaxSelectedOrphans), All: false),
    };

    [Theory]
    [InlineData("/api/v1/purges")]
    [InlineData("/api/v1/interactions")]
    [InlineData("/api/v1/deletions")]
    public async Task TheLargestIdList_IsTakenAsync(string path)
    {
        await using var app = await StartAsync();

        using var response = await app.GetTestClient().PostAsJsonAsync(path, LargestBody(path), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("1000");
    }

    [Fact]
    public async Task ABodyOfTheLimit_IsTakenAsync()
    {
        await using var app = await StartAsync();

        using var response = await PostBytesAsync(app, "/api/v1/unread", AppDefaults.RequestBody.MaxBytes);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ABodyOverTheLimit_IsRefusedAsTooLargeAsync()
    {
        await using var app = await StartAsync();

        using var response = await PostBytesAsync(app, "/api/v1/unread", AppDefaults.RequestBody.MaxBytes + 1);

        await ProblemAssertions.AssertProblemAsync(response, 413, "request_body_too_large", TooLarge);
    }

    [Fact]
    public async Task ABodyOverTheLimit_OutsideTheApi_IsLeftAloneAsync()
    {
        await using var app = await StartAsync();

        using var response = await PostBytesAsync(app, "/elsewhere", AppDefaults.RequestBody.MaxBytes + 1);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheServersOwnBodyLimit_IsSetToTheLimitAsync()
    {
        await using var app = await StartAsync(bodySizeFeature: new BodySizeFeature(readOnly: false));

        var limit = await app.GetTestClient().GetStringAsync("/api/v1/body-limit", TestContext.Current.CancellationToken);

        limit.Should().Be("65536");
    }

    [Fact]
    public async Task TheServersOwnBodyLimit_OnceReadOnly_IsLeftAloneAsync()
    {
        await using var app = await StartAsync(bodySizeFeature: new BodySizeFeature(readOnly: true));

        var limit = await app.GetTestClient().GetStringAsync("/api/v1/body-limit", TestContext.Current.CancellationToken);

        limit.Should().Be("7");
    }

    [Fact]
    public async Task ABodyTheServerFindsTooLargeWhileReading_IsTheSameProblemAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddApiProblems();
        var app = builder.Build();
        app.UseApiProblems();
        app.MapPost("/api/v1/read", () => Results.StatusCode(StatusCodes.Status413PayloadTooLarge));
        await app.StartAsync(TestContext.Current.CancellationToken);
        await using var _ = app;

        using var response = await PostBytesAsync(app, "/api/v1/read", 1);

        await ProblemAssertions.AssertProblemAsync(response, 413, "request_body_too_large", TooLarge);
    }

    // ==========================================================================
    // Requests from another site
    // ==========================================================================

    [Theory]
    [InlineData("cross-site", null)]
    [InlineData("cross-site", AllowedOrigin)]
    [InlineData("same-site", "https://other.example.com")]
    public async Task ARequestFromAnotherSitesPage_IsRefusedAsync(string site, string? origin)
    {
        await using var app = await StartAsync(allowedOrigins: AllowedOrigin);

        using var response = await SendFromAsync(app, "/api/v1/unread", site, origin);

        await ProblemAssertions.AssertProblemAsync(response, 403, "cross_site_request", CrossSite);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("same-origin", null)]
    [InlineData("none", null)]
    [InlineData("same-site", null)]
    [InlineData("same-site", AllowedOrigin)]
    public async Task ARequestFromTheSameOriginOrAnAllowedOne_PassesAsync(string? site, string? origin)
    {
        await using var app = await StartAsync(allowedOrigins: AllowedOrigin);

        using var response = await SendFromAsync(app, "/api/v1/unread", site, origin);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ASameSiteRequest_WithNoOriginsAllowed_IsRefusedAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendFromAsync(app, "/api/v1/unread", "same-site", AllowedOrigin);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ASameSiteRequest_WithTwoOrigins_IsRefusedAsync()
    {
        await using var app = await StartAsync(allowedOrigins: AllowedOrigin);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/unread");
        request.Headers.Add("Sec-Fetch-Site", "same-site");
        request.Headers.Add("Origin", [AllowedOrigin, AllowedOrigin]);

        using var response = await app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ACrossSiteRequest_OutsideTheApi_PassesAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendFromAsync(app, "/elsewhere", "cross-site", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class BodySizeFeature(bool readOnly) : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => readOnly;

        public long? MaxRequestBodySize
        {
            get;
            set => field = readOnly ? throw new InvalidOperationException("The body is already being read.") : value;
        } = 7;
    }
}
