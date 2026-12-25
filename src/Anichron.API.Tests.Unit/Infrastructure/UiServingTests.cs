using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.Json;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class UiServingTests
{
    private static string TestWebRoot => Path.Combine(AppContext.BaseDirectory, "Infrastructure", "TestWebRoot");

    private static async Task<WebApplication> StartAsync(string webRoot)
    {
        var builder = ApiTestHost.CreateBuilder(webRoot);
        builder.WebHost.UseTestServer();
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddAuthorizationPolicies();
        var app = builder.Build();
        app.UseApiProblems();
        app.UseUi();
        app.UseUnroutedAnswers();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapApiEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task<HttpResponseMessage> GetAsync(string path, string? webRoot = null)
    {
        await using var app = await StartAsync(webRoot ?? TestWebRoot);
        using var client = app.GetTestClient();
        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        return response;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string? acceptEncoding, Action<HttpRequestMessage>? configure = null)
    {
        await using var app = await StartAsync(TestWebRoot);
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(method, path);
        if (acceptEncoding is not null)
            request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
        configure?.Invoke(request);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        return response;
    }

    private static Task<HttpResponseMessage> GetAcceptingAsync(string path, string? acceptEncoding)
        => SendAsync(HttpMethod.Get, path, acceptEncoding);

    private static Task<string> BodyAsync(HttpResponseMessage response)
        => response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task HashedAsset_IsServedImmutableForAYearAsync()
    {
        using var response = await GetAsync("/assets/index-Bx7f3k9q.js");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("fixture asset");
        response.Headers.GetValues("Cache-Control").Should().Equal("public, max-age=31536000, immutable");
    }

    [Theory]
    [InlineData("/index.html", "fixture index")]
    [InlineData("/sw.js", "addEventListener")]
    [InlineData("/manifest.webmanifest", "\"name\":\"fixture\"")]
    public async Task UnhashedFile_IsServedNoCacheAsync(string path, string content)
    {
        using var response = await GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(content);
        response.Headers.GetValues("Cache-Control").Should().Equal("no-cache");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/flashbacks/2024/06")]
    public async Task PathWithoutExtension_ServesIndexNoCacheAsync(string path)
    {
        using var response = await GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("fixture index");
        response.Headers.GetValues("Cache-Control").Should().Equal("no-cache");
    }

    [Fact]
    public async Task PathOutsideApiThatOnlyStartsWithApi_ServesIndexAsync()
    {
        using var response = await GetAsync("/apiary");

        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("fixture index");
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/v1/nothing-here")]
    [InlineData("/api/v2/users")]
    [InlineData("/api/v1/nothing-here.json")]
    [InlineData("/api/v1/nothing-here.js.br")]
    public async Task UnknownApiPath_IsAJsonNotFoundAsync(string path)
    {
        using var response = await GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("status").GetInt32().Should().Be(404);
    }

    [Fact]
    public async Task UnknownApiPath_IsAJsonNotFoundForEveryMethodAsync()
    {
        await using var app = await StartAsync(TestWebRoot);
        using var client = app.GetTestClient();

        using var response = await client.DeleteAsync("/api/v1/nothing-here", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task KnownApiRouteWithTheWrongMethod_StaysMethodNotAllowedAsync()
    {
        using var response = await GetAsync("/api/v1/auth/login");

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Theory]
    [InlineData("/missing.js")]
    [InlineData("/assets/index-Missing0.js")]
    [InlineData("/favicon.ico")]
    public async Task UnknownPathWithAnExtension_IsAPlainNotFoundAsync(string path)
    {
        using var response = await GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentLength.Should().Be(0);
    }

    [Fact]
    public async Task PathWithoutExtension_IsNotFoundForAMethodOtherThanGetOrHeadAsync()
    {
        await using var app = await StartAsync(TestWebRoot);
        using var client = app.GetTestClient();

        using var response = await client.PostAsync("/login", null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentLength.Should().Be(0);
    }

    [Fact]
    public async Task PathWithoutExtension_ServesIndexToHeadAsync()
    {
        await using var app = await StartAsync(TestWebRoot);
        using var client = app.GetTestClient();

        using var request = new HttpRequestMessage(HttpMethod.Head, "/login");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
    }

    [Theory]
    [InlineData("br, gzip", "br", "fixture asset, brotli copy")]
    [InlineData("gzip, br", "br", "fixture asset, brotli copy")]
    [InlineData("BR", "br", "fixture asset, brotli copy")]
    [InlineData("gzip;q=0.9, br;q=0.1", "br", "fixture asset, brotli copy")]
    [InlineData("*", "br", "fixture asset, brotli copy")]
    [InlineData("gzip", "gzip", "fixture asset, gzip copy")]
    [InlineData("br;q=0, gzip", "gzip", "fixture asset, gzip copy")]
    [InlineData("br;q=0, *", "gzip", "fixture asset, gzip copy")]
    [InlineData("gzip, *;q=0", "gzip", "fixture asset, gzip copy")]
    public async Task FileWithCopies_IsServedInTheFirstCodingTheRequestAllowsAsync(
        string acceptEncoding, string coding, string content)
    {
        using var response = await GetAcceptingAsync("/assets/index-Bx7f3k9q.js", acceptEncoding);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Equal(coding);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/javascript");
        response.Headers.Vary.Should().Equal("Accept-Encoding");
        response.Headers.GetValues("Cache-Control").Should().Equal("public, max-age=31536000, immutable");
        (await BodyAsync(response)).Should().Contain(content);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("br;q=0")]
    [InlineData("*;q=0")]
    [InlineData("identity")]
    [InlineData("deflate")]
    public async Task FileWithCopies_IsServedAsItIsWhenTheRequestAllowsNoCopyAsync(string? acceptEncoding)
    {
        using var response = await GetAcceptingAsync("/assets/index-Bx7f3k9q.js", acceptEncoding);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Headers.Vary.Should().Equal("Accept-Encoding");
        response.Headers.GetValues("Cache-Control").Should().Equal("public, max-age=31536000, immutable");
        (await BodyAsync(response)).Should().Contain("fixture asset").And.NotContain("copy");
    }

    [Theory]
    [InlineData("/login", "br, gzip", "br", "fixture index, brotli copy")]
    [InlineData("/", "gzip", "gzip", "fixture index, gzip copy")]
    [InlineData("/index.html", "br", "br", "fixture index, brotli copy")]
    public async Task Index_IsServedCompressedForTheAppRouteFallbackTooAsync(
        string path, string acceptEncoding, string coding, string content)
    {
        using var response = await GetAcceptingAsync(path, acceptEncoding);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Equal(coding);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.Vary.Should().Equal("Accept-Encoding");
        response.Headers.GetValues("Cache-Control").Should().Equal("no-cache");
        (await BodyAsync(response)).Should().Contain(content);
    }

    [Fact]
    public async Task FileWithOnlyAGzipCopy_IsServedGzipToARequestThatPrefersBrotliAsync()
    {
        using var response = await GetAcceptingAsync("/sw.js", "br, gzip");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Equal("gzip");
        response.Headers.Vary.Should().Equal("Accept-Encoding");
        (await BodyAsync(response)).Should().Contain("gzip copy");
    }

    [Fact]
    public async Task FileWithoutCopies_IsServedAsItIsWithoutVaryAsync()
    {
        using var response = await GetAcceptingAsync("/manifest.webmanifest", "br, gzip");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Headers.Vary.Should().BeEmpty();
        (await BodyAsync(response)).Should().Contain("\"name\":\"fixture\"");
    }

    [Fact]
    public async Task Head_OfAFileWithCopies_DescribesTheCompressedCopyAsync()
    {
        var copy = Path.Combine(TestWebRoot, "assets", "index-Bx7f3k9q.js.br");

        using var response = await SendAsync(HttpMethod.Head, "/assets/index-Bx7f3k9q.js", "br");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().Equal("br");
        response.Content.Headers.ContentLength.Should().Be(new FileInfo(copy).Length);
        response.Headers.Vary.Should().Equal("Accept-Encoding");
    }

    [Fact]
    public async Task EachVariant_HasItsOwnETagAndAnswersItsConditionalRequestAsync()
    {
        using var brotli = await GetAcceptingAsync("/assets/index-Bx7f3k9q.js", "br");
        using var original = await GetAcceptingAsync("/assets/index-Bx7f3k9q.js", null);
        var tag = brotli.Headers.ETag!.ToString();

        using var revalidated = await SendAsync(
            HttpMethod.Get, "/assets/index-Bx7f3k9q.js", "br",
            request => request.Headers.TryAddWithoutValidation("If-None-Match", tag));

        original.Headers.ETag!.ToString().Should().NotBe(tag);
        revalidated.StatusCode.Should().Be(HttpStatusCode.NotModified);
        revalidated.Headers.Vary.Should().Equal("Accept-Encoding");
        revalidated.Headers.GetValues("Cache-Control").Should().Equal("public, max-age=31536000, immutable");
    }

    [Theory]
    [InlineData("/assets/index-Bx7f3k9q.js.br")]
    [InlineData("/assets/index-Bx7f3k9q.js.gz")]
    [InlineData("/index.html.br")]
    [InlineData("/sw.js.GZ")]
    public async Task DirectRequestForACopy_IsAPlainNotFoundAsync(string path)
    {
        using var response = await GetAcceptingAsync(path, "br, gzip");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentLength.Should().Be(0);
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
    }

    [Fact]
    public async Task FileWithCopies_IsNotFoundWithoutACodingForAMethodOtherThanGetOrHeadAsync()
    {
        using var response = await SendAsync(HttpMethod.Post, "/assets/index-Bx7f3k9q.js", "br, gzip");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Headers.Vary.Should().BeEmpty();
    }

    [Fact]
    public async Task ApiResponse_IsNeverCompressedAsync()
    {
        using var response = await GetAcceptingAsync("/api/v1/healthz", "br, gzip");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Headers.Vary.Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutABuiltUi_TheApiStillServesAndTheAppIsNotFoundAsync()
    {
        var missing = Path.Combine(AppContext.BaseDirectory, "no-ui-built");

        using var health = await GetAsync("/api/v1/healthz", missing);
        using var app = await GetAsync("/", missing);

        health.StatusCode.Should().Be(HttpStatusCode.OK);
        app.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
