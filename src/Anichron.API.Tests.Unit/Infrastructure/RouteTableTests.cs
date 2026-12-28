using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class RouteTableTests(RouteTableTests.RouteTable table) : IClassFixture<RouteTableTests.RouteTable>
{
    internal sealed record Route(string Method, string Pattern, bool Anonymous, string[] Policies, bool Authenticated, string? RateLimit, string[] Tags, int[] Statuses, bool RefusesMustChangePassword, bool AllowedWhileMustChangePassword);

    public sealed class RouteTable : IAsyncLifetime
    {
        internal IReadOnlyList<Route> Routes { get; private set; } = [];

        public async ValueTask InitializeAsync() => Routes = await ReadAsync(app => app.MapApiEndpoints());

        internal static async Task<IReadOnlyList<Route>> ReadAsync(Action<WebApplication> map)
        {
            var builder = ApiTestHost.CreateBuilder();
            builder.Services.AddAuthorizationPolicies();
            await using var app = builder.Build();
            var policies = app.Services.GetRequiredService<IAuthorizationPolicyProvider>();

            map(app);

            List<Route> routes = [];
            foreach (var endpoint in ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>())
            {
                var refusesMustChangePassword = await RefusesMustChangePasswordAsync(policies, endpoint);
                routes.AddRange((endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                    .Select(method => new Route(
                        method,
                        "/" + endpoint.RoutePattern.RawText!.Trim('/'),
                        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null,
                        [.. endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).OfType<string>()],
                        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(),
                        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName,
                        [.. endpoint.Metadata.GetOrderedMetadata<ITagsMetadata>().SelectMany(t => t.Tags)],
                        [.. endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().Select(p => p.StatusCode)],
                        refusesMustChangePassword,
                        endpoint.Metadata.GetMetadata<AllowedWhileMustChangePasswordAttribute>() is not null)));
            }

            return routes;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static async Task<bool> RefusesMustChangePasswordAsync(IAuthorizationPolicyProvider policies, Endpoint endpoint)
        {
            var policy = await AuthorizationPolicy.CombineAsync(
                policies,
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
            return policy?.Requirements.OfType<MustChangePasswordRequirement>().Any() == true;
        }
    }

    private IReadOnlyList<Route> Routes => table.Routes;

    private Route Find(string method, string pattern)
        => Routes.Should().ContainSingle(r => r.Method == method && r.Pattern == pattern,
            $"{method} {pattern} must be mapped exactly once").Which;

    [Theory]
    [InlineData("POST", "/api/v1/auth/register", "auth-sensitive")]
    [InlineData("POST", "/api/v1/auth/login", "auth-sensitive")]
    [InlineData("POST", "/api/v1/auth/login/mobile", "auth-sensitive")]
    [InlineData("POST", "/api/v1/auth/refresh", "auth-refresh")]
    public void AnonymousAuthRoutes_AreRateLimited(string method, string pattern, string rateLimit)
    {
        var route = Find(method, pattern);

        route.Anonymous.Should().BeTrue();
        route.RateLimit.Should().Be(rateLimit);
    }

    [Fact]
    public void Logout_RequiresAnAuthenticatedUser()
    {
        var route = Find("POST", "/api/v1/auth/logout");

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
    }

    [Theory]
    [InlineData("GET", "/api/v1/users/me", null)]
    [InlineData("POST", "/api/v1/users/me/password", "auth-sensitive")]
    [InlineData("PUT", "/api/v1/users/me/language", null)]
    [InlineData("PUT", "/api/v1/users/me/opening", null)]
    [InlineData("PUT", "/api/v1/users/me/reactions", null)]
    [InlineData("PUT", "/api/v1/users/me/year-change", null)]
    [InlineData("PUT", "/api/v1/users/me/glass", null)]
    public void SelfServiceUserRoutes_RequireAuthenticationButNotAdmin(string method, string pattern, string? rateLimit)
    {
        var route = Find(method, pattern);

        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
        route.RateLimit.Should().Be(rateLimit);
    }

    [Theory]
    [InlineData("POST", "/api/v1/users", "auth-sensitive")]
    [InlineData("GET", "/api/v1/users", null)]
    [InlineData("GET", "/api/v1/users/{userId:guid}", null)]
    [InlineData("PATCH", "/api/v1/users/{userId:guid}", "auth-sensitive")]
    [InlineData("DELETE", "/api/v1/users/{userId:guid}", "auth-sensitive")]
    [InlineData("POST", "/api/v1/users/{userId:guid}/password-reset", "auth-sensitive")]
    public void AdminRoutes_RequireTheAdminPolicy(string method, string pattern, string? rateLimit)
    {
        var route = Find(method, pattern);

        route.Anonymous.Should().BeFalse();
        route.Policies.Should().Contain(AuthPolicies.Admin);
        route.RateLimit.Should().Be(rateLimit);
    }

    private static IEnumerable<string> UnderAdminWithoutTheAdminPolicy(IEnumerable<Route> routes)
        => routes.Where(r => (r.Pattern + "/").StartsWith("/api/v1/admin/", StringComparison.OrdinalIgnoreCase)
                && (r.Anonymous || !r.Policies.Contains(AuthPolicies.Admin)))
            .Select(r => $"{r.Method} {r.Pattern}");

    [Fact]
    public void EveryRouteUnderAdmin_RequiresTheAdminPolicy()
        => UnderAdminWithoutTheAdminPolicy(Routes).Should().BeEmpty();

    [Fact]
    public async Task ARouteUnderAdminThatAsksForLess_IsRefused()
    {
        var planted = await RouteTable.ReadAsync(app =>
        {
            app.MapGet("/api/v1/admin/user", () => "").RequireUser();
            app.MapGet("/api/v1/Admin/cased", () => "").RequireUser();
            app.MapGet("/api/v1/admin", () => "").RequireUser();
            app.MapGet("/api/v1/admin/anonymous", () => "").RequireAdmin().AllowAnonymous();
            app.MapGet("/api/v1/admin/undeclared", () => "");
            app.MapGet("/api/v1/admin/admin", () => "").RequireAdmin();
            app.MapGet("/api/v1/administered", () => "").RequireUser();
        });

        UnderAdminWithoutTheAdminPolicy(planted).Should().BeEquivalentTo(
            "GET /api/v1/admin/user", "GET /api/v1/Admin/cased", "GET /api/v1/admin",
            "GET /api/v1/admin/anonymous", "GET /api/v1/admin/undeclared");
    }

    [Fact]
    public void AuthRoutes_AreTaggedAuth()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/auth/", StringComparison.Ordinal))
            .Should().OnlyContain(r => r.Tags.SequenceEqual(new[] { "Auth" }));

    [Fact]
    public void UserRoutes_AreTaggedUsers()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/users", StringComparison.Ordinal))
            .Should().OnlyContain(r => r.Tags.SequenceEqual(new[] { "Users" }));

    [Theory]
    [InlineData("GET", "/api/v1/proxies/{assetId:guid}/{type}")]
    [InlineData("PATCH", "/api/v1/assets/{assetId:guid}/interaction")]
    [InlineData("GET", "/api/v1/assets/hidden")]
    [InlineData("GET", "/api/v1/assets/undated")]
    [InlineData("GET", "/api/v1/assets/soft-deleted")]
    [InlineData("POST", "/api/v1/assets/purges")]
    [InlineData("PATCH", "/api/v1/assets/interactions")]
    public void MediaRoutes_RequireAnAuthenticatedUserButNotAdmin(string method, string pattern)
    {
        var route = Find(method, pattern);

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
    }

    [Theory]
    [InlineData("/api/v1/assets")]
    [InlineData("/api/v1/proxies")]
    public void MediaRoutes_AreTaggedMedia(string prefix)
        => Routes.Where(r => r.Pattern.StartsWith(prefix, StringComparison.Ordinal))
            .Should().NotBeEmpty().And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Media" }));

    [Theory]
    [InlineData("/api/v1/flashbacks/on-this-day")]
    [InlineData("/api/v1/flashbacks/days")]
    public void FlashbackRoute_RequiresAnAuthenticatedUserButNotAdmin(string pattern)
    {
        var route = Find("GET", pattern);

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
    }

    [Fact]
    public void SeenRoute_RequiresAnAuthenticatedUserButNotAdmin()
    {
        var route = Find("PUT", "/api/v1/flashbacks/days/{date}/seen");

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
    }

    [Fact]
    public void FlashbackRoutes_AreTaggedFlashbacks()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/flashbacks", StringComparison.Ordinal))
            .Should().NotBeEmpty().And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Flashbacks" }));

    [Theory]
    [InlineData("GET", "/api/v1/library")]
    [InlineData("PUT", "/api/v1/library/{list}/visit")]
    public void LibraryRoute_RequiresAnAuthenticatedUserButNotAdminAndIsTaggedLibrary(string method, string pattern)
    {
        var route = Find(method, pattern);

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
        route.Tags.Should().Equal("Library");
    }

    [Fact]
    public void BurstMembersRoute_RequiresAnAuthenticatedUserButNotAdminAndIsTaggedBursts()
    {
        var route = Find("GET", "/api/v1/bursts/{burstId:guid}/assets");

        route.Anonymous.Should().BeFalse();
        route.Authenticated.Should().BeTrue();
        route.Policies.Should().NotContain(AuthPolicies.Admin);
        route.Tags.Should().Equal("Bursts");
    }

    [Theory]
    [InlineData("/api/v1/admin/work-items")]
    [InlineData("/api/v1/admin/work-items/{workItemId:guid}")]
    [InlineData("/api/v1/admin/work-items/events")]
    [InlineData("/api/v1/admin/work-items/counts")]
    public void WorkItemRoutes_RequireTheAdminPolicyWithoutRateLimit(string pattern)
        => AssertAdminWithoutRateLimit(Find("GET", pattern));

    [Fact]
    public void CancelWorkItemRoute_RequiresTheAdminPolicyWithoutRateLimit()
        => AssertAdminWithoutRateLimit(Find("POST", "/api/v1/admin/work-items/{workItemId:guid}/cancel"));

    [Fact]
    public void QueueWorkRoute_RequiresTheAdminPolicyWithoutRateLimit()
        => AssertAdminWithoutRateLimit(Find("POST", "/api/v1/admin/work-items"));

    [Theory]
    [InlineData("GET", "/api/v1/admin/storage-configs")]
    [InlineData("POST", "/api/v1/admin/storage-configs")]
    [InlineData("POST", "/api/v1/admin/storage-configs/{configId:guid}/disable")]
    [InlineData("POST", "/api/v1/admin/storage-configs/{configId:guid}/enable")]
    [InlineData("DELETE", "/api/v1/admin/storage-configs/{configId:guid}")]
    public void StorageConfigRoutes_RequireTheAdminPolicyWithoutRateLimit(string method, string pattern)
        => AssertAdminWithoutRateLimit(Find(method, pattern));

    [Fact]
    public void WorkersRoute_RequiresTheAdminPolicyWithoutRateLimit()
        => AssertAdminWithoutRateLimit(Find("GET", "/api/v1/admin/workers"));

    [Fact]
    public void WorkerRoutes_AreTaggedWorkers()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/admin/workers", StringComparison.Ordinal))
            .Should().HaveCount(1).And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Workers" }));

    [Fact]
    public void WorkSchedulesRoute_RequiresTheAdminPolicyWithoutRateLimit()
        => AssertAdminWithoutRateLimit(Find("GET", "/api/v1/admin/work-schedules"));

    [Fact]
    public void WorkScheduleIntervalRoute_RequiresTheAdminPolicyWithoutRateLimit()
        => AssertAdminWithoutRateLimit(Find("PUT", "/api/v1/admin/work-schedules/{kind}"));

    [Fact]
    public void WorkScheduleRoutes_AreTaggedWorkSchedules()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/admin/work-schedules", StringComparison.Ordinal))
            .Should().HaveCount(2).And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Work schedules" }));

    [Fact]
    public void StorageConfigRoutes_AreTaggedStorageConfigs()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/admin/storage-configs", StringComparison.Ordinal))
            .Should().HaveCount(5).And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Storage configs" }));

    private static void AssertAdminWithoutRateLimit(Route route)
    {

        route.Anonymous.Should().BeFalse();
        route.Policies.Should().Contain(AuthPolicies.Admin);
        route.RateLimit.Should().BeNull();
    }

    [Fact]
    public void WorkItemRoutes_AreTaggedWorkItems()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/admin/work-items", StringComparison.Ordinal))
            .Should().HaveCount(6).And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Work items" }));

    [Theory]
    [InlineData("POST", "/api/v1/admin/proxy-sweeps")]
    [InlineData("GET", "/api/v1/admin/proxy-sweeps/{sweepId:guid}/orphans")]
    [InlineData("POST", "/api/v1/admin/proxy-sweeps/{sweepId:guid}/deletions")]
    public void ProxySweepRoutes_RequireTheAdminPolicyWithoutRateLimit(string method, string pattern)
        => AssertAdminWithoutRateLimit(Find(method, pattern));

    [Fact]
    public void ProxySweepRoutes_AreTaggedProxySweeps()
        => Routes.Where(r => r.Pattern.StartsWith("/api/v1/admin/proxy-sweeps", StringComparison.Ordinal))
            .Should().HaveCount(3).And.OnlyContain(r => r.Tags.SequenceEqual(new[] { "Proxy sweeps" }));

    [Fact]
    public void OnlySigningInRegisteringAndHealthz_AreOpenToASignedOutCaller()
        => Routes.Where(r => r.Anonymous).Select(r => $"{r.Method} {r.Pattern}")
            .Should().BeEquivalentTo(
                "POST /api/v1/auth/register", "POST /api/v1/auth/login", "POST /api/v1/auth/login/mobile",
                "POST /api/v1/auth/refresh", "GET /api/v1/healthz");

    [Fact]
    public void EveryRouteButHealthz_DeclaresASuccess()
        => Routes.Where(r => r.Pattern != "/api/v1/healthz" && r.Statuses.All(status => status >= 400))
            .Select(r => $"{r.Method} {r.Pattern}").Should().BeEmpty();

    [Fact]
    public void EveryProtectedRoute_DeclaresTheUnauthorizedItCauses()
        => Routes.Where(r => r.Authenticated && !r.Anonymous && !r.Statuses.Contains(401))
            .Select(r => $"{r.Method} {r.Pattern}").Should().BeEmpty();

    [Fact]
    public void EveryRateLimitedRoute_DeclaresTheTooManyRequestsItCauses()
        => Routes.Where(r => r.RateLimit is not null && !r.Statuses.Contains(429))
            .Select(r => $"{r.Method} {r.Pattern}").Should().BeEmpty();

    [Fact]
    public void EveryRoute_IsAnonymousOrProtected()
        => Routes.Where(r => !r.Anonymous && !r.Authenticated)
            .Select(r => $"{r.Method} {r.Pattern}").Should().BeEmpty();

    [Fact]
    public void EveryProtectedRoute_RefusesAUserWhosePasswordMustChange()
        => Routes.Where(r => r.Authenticated && !r.Anonymous && !r.RefusesMustChangePassword)
            .Select(r => $"{r.Method} {r.Pattern}").Should().BeEmpty();

    [Fact]
    public void OnlyWhoAmIChangePasswordAndSignOut_AreAllowedWhilePasswordMustChange()
        => Routes.Where(r => r.AllowedWhileMustChangePassword).Select(r => $"{r.Method} {r.Pattern}")
            .Should().BeEquivalentTo("GET /api/v1/users/me", "POST /api/v1/users/me/password", "POST /api/v1/auth/logout");

    [Fact]
    public void EveryMappedRoute_IsCoveredByTheTestsAbove()
        => Routes.Should().HaveCount(49);
}
