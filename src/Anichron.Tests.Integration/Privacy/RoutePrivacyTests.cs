using Anichron.API.Tests.Unit.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Anichron.Tests.Integration.Privacy;

/// <summary>
/// The API's own host on a migrated database, connected as the runtime role: every route, tried by the owner of a
/// library, another user, an admin and a signed-out caller. Only the proxy disk is a double.
/// </summary>
/// <param name="server">The database server.</param>
public sealed class RoutePrivacyTests(PostgresServer server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryMappedRoute_IsTriedByTheTestsBelowAsync()
    {
        await using var host = new ApiWebHost(web => web.UseEnvironment("Production"));
        var mapped = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => $"{method} /{endpoint.RoutePattern.RawText!.Trim('/')}"));

        RouteAttempts.All(new PrivateLibraries()).Select(attempt => attempt.Route).Distinct().Should().BeEquivalentTo(mapped);
    }

    [Fact]
    public async Task TheOwner_ReadsTheirLibraryAndChangesItAsync()
    {
        await using var api = await PrivacyApi.StartAsync(server, Ct);

        var problems = await api.TryAsync(RouteAttempts.All(api.Libraries), api.Libraries.Owner, attempt => attempt.Owner, OwnersRows.ChangedByEveryWrite, Ct);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task AnotherUser_SeesAndChangesNothingOfTheOwnersAsync()
    {
        await using var api = await PrivacyApi.StartAsync(server, Ct);

        var problems = await api.TryAsync(RouteAttempts.All(api.Libraries), api.Libraries.Other, attempt => attempt.Other, OwnersRows.Untouched, Ct);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task ASignedOutCaller_SeesAndChangesNothingOfTheOwnersAsync()
    {
        await using var api = await PrivacyApi.StartAsync(server, Ct);

        var problems = await api.TryAsync(RouteAttempts.All(api.Libraries), caller: null, attempt => attempt.SignedOut, OwnersRows.Untouched, Ct);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_OnAUsersRoute_SeesAndChangesNothingOfTheOwnersAsync()
    {
        await using var api = await PrivacyApi.StartAsync(server, Ct);

        var problems = await api.TryAsync(
            [.. RouteAttempts.OpenRoutes(), .. RouteAttempts.UserRoutes(api.Libraries)], api.Libraries.Admin, attempt => attempt.Admin, OwnersRows.Untouched, Ct);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdmin_OnAnAdminRoute_SeesOnlyOperationalDataAsync()
    {
        await using var api = await PrivacyApi.StartAsync(server, Ct);

        var problems = await api.TryAsync(
            RouteAttempts.AdminRoutes(api.Libraries), api.Libraries.Admin, attempt => attempt.Admin, OwnersRows.NotCompared, Ct);

        problems.Should().BeEmpty();
    }
}
