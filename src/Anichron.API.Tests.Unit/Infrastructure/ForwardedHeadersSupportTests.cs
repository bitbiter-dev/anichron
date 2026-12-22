using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ForwardedHeadersSupportTests
{
    private const string PeerHeader = "X-Test-Peer";
    private const string UntrustedPeer = "203.0.113.5";
    private const string TrustedPeer = "10.0.0.2";

    private readonly FakeLogCollector logs = new();

    private async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ForwardedHeaders:KnownProxies"] = TrustedPeer });
        builder.Logging.AddProvider(new FakeLoggerProvider(logs));
        builder.Services.AddForwardedHeadersSupport(builder.Configuration);

        var app = builder.Build();
        app.UseSecurityHeaders();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[PeerHeader].ToString());
            return next(context);
        });
        app.UseForwardedHeadersSupport();
        app.MapGet("/probe", (HttpContext context) => context.Connection.RemoteIpAddress!.ToString());

        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task<HttpResponseMessage> SendAsync(WebApplication app, string peer, params (string Name, string Value)[] headers)
    {
        using var client = app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/probe");
        request.Headers.Add(PeerHeader, peer);
        foreach (var (name, value) in headers)
            request.Headers.Add(name, value);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        await response.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken);
        return response;
    }

    private static bool IsWarning(FakeLogRecord record) => record.Category == typeof(UntrustedProxyWarning).FullName;

    private void ShouldHaveWarnedOnceAbout(string peer)
    {
        var warning = logs.GetSnapshot().Should().ContainSingle(record => IsWarning(record)).Which;
        warning.Level.Should().Be(LogLevel.Warning);
        warning.Message.Should().Be(WarningFor(peer));
    }

    private void ShouldNotHaveWarned() => logs.GetSnapshot().Should().NotContain(record => IsWarning(record));

    private static string WarningFor(string peer)
        => $"A request from {peer} carried an X-Forwarded-For the API did not apply: that address is not a trusted proxy, or the header does not parse. "
            + "Every client behind it shares one rate-limit bucket, and gets no Strict-Transport-Security over HTTPS. If it is your reverse proxy, add its address to "
            + "FORWARDEDHEADERS__KNOWNPROXIES or FORWARDEDHEADERS__KNOWNNETWORKS (docs/self-hosting.md, \"Reverse proxy\"). "
            + "Logged once per process.";

    [Fact]
    public async Task TrustedProxy_ForwardedHttps_GetsStrictTransportSecurityAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, TrustedPeer, ("X-Forwarded-For", "198.51.100.1"), ("X-Forwarded-Proto", "https"));

        response.Headers.Should().ContainKey("Strict-Transport-Security")
            .WhoseValue.Should().ContainSingle().Which.Should().Be("max-age=31536000");
    }

    [Fact]
    public async Task UntrustedPeer_ForwardedHttps_GetsNoStrictTransportSecurityAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, UntrustedPeer, ("X-Forwarded-For", "198.51.100.1"), ("X-Forwarded-Proto", "https"));

        response.Headers.Contains("Strict-Transport-Security").Should().BeFalse();
    }

    [Fact]
    public async Task UntrustedPeer_ForwardedFor_WarnsOnceNamingTheSettingsAsync()
    {
        await using var app = await StartAsync();

        using var first = await SendAsync(app, UntrustedPeer, ("X-Forwarded-For", "198.51.100.1"));
        using var second = await SendAsync(app, UntrustedPeer, ("X-Forwarded-For", "198.51.100.2"));

        ShouldHaveWarnedOnceAbout(UntrustedPeer);
    }

    [Fact]
    public async Task TrustedProxy_ThenUntrustedPeer_WarnsForTheUntrustedOneAsync()
    {
        await using var app = await StartAsync();

        using var trusted = await SendAsync(app, TrustedPeer, ("X-Forwarded-For", "198.51.100.1"));
        ShouldNotHaveWarned();
        using var untrusted = await SendAsync(app, UntrustedPeer, ("X-Forwarded-For", "198.51.100.2"));

        ShouldHaveWarnedOnceAbout(UntrustedPeer);
    }

    [Fact]
    public async Task TrustedProxy_ForwardedChain_DoesNotWarnAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, TrustedPeer, ("X-Forwarded-For", "192.0.2.7, 198.51.100.1"));

        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("198.51.100.1");
        ShouldNotHaveWarned();
    }

    [Fact]
    public async Task TrustedProxy_UnparseableForwardedFor_WarnsAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, TrustedPeer, ("X-Forwarded-For", "unknown"));

        ShouldHaveWarnedOnceAbout(TrustedPeer);
    }

    [Fact]
    public async Task UntrustedPeer_NoForwardedFor_DoesNotWarnAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, UntrustedPeer, ("X-Forwarded-Proto", "https"));

        ShouldNotHaveWarned();
    }

    [Fact]
    public async Task UntrustedIpv4MappedPeer_IsNamedByItsIpv4AddressAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, $"::ffff:{UntrustedPeer}", ("X-Forwarded-For", "198.51.100.1"));

        ShouldHaveWarnedOnceAbout(UntrustedPeer);
    }

    [Fact]
    public async Task UntrustedIpv6Peer_IsNamedAsItIsAsync()
    {
        await using var app = await StartAsync();

        using var response = await SendAsync(app, "2001:db8::5", ("X-Forwarded-For", "198.51.100.1"));

        ShouldHaveWarnedOnceAbout("2001:db8::5");
    }
}
