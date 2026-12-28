using Anichron.API.Endpoints;
using Anichron.API.Endpoints.Admin;
using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using static Anichron.API.Tests.Unit.Endpoints.ProblemAssertions;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class RequestBodyBindingTests : IClassFixture<RequestBodyBindingTests.ServedApi>
{
    private static readonly Guid CallerId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid OtherId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    public sealed class ServedApi : IAsyncLifetime
    {
        private AuthenticatedTestApp? app;

        internal IAuthService Auth { get; } = Substitute.For<IAuthService>();
        internal IAdminUserService AdminUsers { get; } = Substitute.For<IAdminUserService>();
        internal IAdminStorageConfigService StorageConfigs { get; } = Substitute.For<IAdminStorageConfigService>();
        internal IAssetInteractionWriter Interactions { get; } = Substitute.For<IAssetInteractionWriter>();
        internal IWorkItemReader WorkItems { get; } = Substitute.For<IWorkItemReader>();
        internal ISoftDeletedAssetReader SoftDeleted { get; } = Substitute.For<ISoftDeletedAssetReader>();

        internal HttpClient Client => app!.Client;

        public async ValueTask InitializeAsync()
            => app = await AuthenticatedTestApp.StartAsync(
                api =>
                {
                    api.MapAuthEndpoints();
                    api.MapUserEndpoints();
                    api.MapAdminEndpoints();
                    api.MapMediaEndpoints();
                    api.MapProxySweepEndpoints();
                    api.MapStorageConfigEndpoints();
                },
                services =>
                {
                    services.AddSingleton(Auth);
                    services.AddSingleton(AdminUsers);
                    services.AddSingleton(StorageConfigs);
                    services.AddSingleton(Interactions);
                    services.AddSingleton(Substitute.For<IAssetViewReader>());
                    services.AddSingleton(SoftDeleted);
                    services.AddSingleton(WorkItems);
                    services.AddSingleton(Substitute.For<IProxyOrphanReader>());
                    services.AddSingleton(Substitute.For<IWorkQueue>());
                    services.AddSingleton(Substitute.For<IStorageConfigStopper>());
                    services.AddSingleton(Substitute.For<IUserStorageConfigRepository>());
                    services.AddSingleton(Substitute.For<IUserRepository>());
                    services.AddSingleton(Substitute.For<IWorkerPresenceReader>());
                    services.AddSingleton(Substitute.For<IAdminResponseMapper>());
                    services.AddSingleton(new AuthCookieSettings { RefreshTokenDays = 7 });
                    services.AddSingleton(Substitute.For<IClock>());
                    services.AddSingleton<ISessionResponseMapper, SessionResponseMapper>();
                });

        internal void ClearReceivedCalls()
        {
            Auth.ClearReceivedCalls();
            AdminUsers.ClearReceivedCalls();
            StorageConfigs.ClearReceivedCalls();
            Interactions.ClearReceivedCalls();
            WorkItems.ClearReceivedCalls();
            SoftDeleted.ClearReceivedCalls();
        }

        public async ValueTask DisposeAsync()
        {
            if (app is not null)
                await app.DisposeAsync();
        }
    }

    private readonly HttpClient client;
    private readonly IAuthService auth;
    private readonly IAdminUserService adminUsers;
    private readonly IAdminStorageConfigService storageConfigs;
    private readonly IAssetInteractionWriter interactions;
    private readonly IWorkItemReader workItems;
    private readonly ISoftDeletedAssetReader softDeleted;

    public RequestBodyBindingTests(ServedApi api)
    {
        api.ClearReceivedCalls();
        client = api.Client;
        auth = api.Auth;
        adminUsers = api.AdminUsers;
        storageConfigs = api.StorageConfigs;
        interactions = api.Interactions;
        workItems = api.WorkItems;
        softDeleted = api.SoftDeleted;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string json)
    {
        using var request = new HttpRequestMessage(method, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add(AuthenticatedTestApp.UserHeader, CallerId.ToString());
        request.Headers.Add(AuthenticatedTestApp.AdminHeader, "true");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static TheoryData<string, string, string> BodiesMissingARequiredField => new()
    {
        { "POST", "/api/v1/auth/login", /*lang=json,strict*/ """{"password":"SecurePass1!"}""" },
        { "POST", "/api/v1/auth/login", /*lang=json,strict*/ """{"usernameOrEmail":"alice"}""" },
        { "POST", "/api/v1/auth/login", /*lang=json,strict*/ """{"usernameOrEmail":null,"password":"SecurePass1!"}""" },
        { "POST", "/api/v1/auth/login", /*lang=json,strict*/ """{"usernameOrEmail":"alice","password":null}""" },
        { "POST", "/api/v1/auth/login/mobile", /*lang=json,strict*/ """{"password":"SecurePass1!"}""" },
        { "POST", "/api/v1/auth/login/mobile", /*lang=json,strict*/ """{"usernameOrEmail":"alice"}""" },
        { "POST", "/api/v1/auth/login/mobile", /*lang=json,strict*/ """{"usernameOrEmail":null,"password":"SecurePass1!"}""" },
        { "POST", "/api/v1/auth/login/mobile", /*lang=json,strict*/ """{"usernameOrEmail":"alice","password":null}""" },
        { "POST", "/api/v1/auth/register", /*lang=json,strict*/ """{"username":"alice","email":"alice@example.com","password":"SecurePass1!"}""" },
        { "POST", "/api/v1/auth/register", /*lang=json,strict*/ """{"username":"alice","email":null,"password":"SecurePass1!","inviteToken":"inv"}""" },
        { "POST", "/api/v1/auth/refresh", /*lang=json,strict*/ "{}" },
        { "POST", "/api/v1/auth/refresh", /*lang=json,strict*/ """{"refreshToken":null}""" },
        { "POST", "/api/v1/auth/logout", /*lang=json,strict*/ "{}" },
        { "POST", "/api/v1/users/me/password", /*lang=json,strict*/ """{"currentPassword":"OldPass1!"}""" },
        { "POST", "/api/v1/users/me/password", /*lang=json,strict*/ """{"currentPassword":"OldPass1!","newPassword":null}""" },
        { "POST", "/api/v1/users", /*lang=json,strict*/ """{"username":"alice"}""" },
        { "POST", "/api/v1/users", /*lang=json,strict*/ """{"username":"alice","email":null}""" },
        { "POST", "/api/v1/admin/storage-configs", /*lang=json,strict*/ """{"userId":"bbbbbbbb-0000-0000-0000-000000000002"}""" },
        { "POST", "/api/v1/admin/storage-configs", /*lang=json,strict*/ """{"userId":"bbbbbbbb-0000-0000-0000-000000000002","rootPath":null}""" },
        { "POST", "/api/v1/assets/purges", /*lang=json,strict*/ "{}" },
        { "POST", "/api/v1/assets/purges", /*lang=json,strict*/ """{"assetIds":null}""" },
        { "PATCH", "/api/v1/assets/interactions", /*lang=json,strict*/ "{}" },
        { "PATCH", "/api/v1/assets/interactions", /*lang=json,strict*/ """{"assetIds":null,"hidden":false}""" },
        { "PATCH", "/api/v1/assets/interactions", /*lang=json,strict*/ """{"assetIds":["bbbbbbbb-0000-0000-0000-000000000002"]}""" },
    };

    private static readonly string TooLong = new('a', 1025);
    private static readonly string Longest = new('a', 1024);

    public static TheoryData<string, string, string> BodiesWithAFieldTooLong => new()
    {
        { "/api/v1/auth/login", "usernameOrEmail", $$"""{"usernameOrEmail":"{{TooLong}}","password":"SecurePass1!"}""" },
        { "/api/v1/auth/login", "password", $$"""{"usernameOrEmail":"alice","password":"{{TooLong}}"}""" },
        { "/api/v1/auth/login/mobile", "usernameOrEmail", $$"""{"usernameOrEmail":"{{TooLong}}","password":"SecurePass1!"}""" },
        { "/api/v1/auth/login/mobile", "password", $$"""{"usernameOrEmail":"alice","password":"{{TooLong}}"}""" },
        { "/api/v1/users/me/password", "currentPassword", $$"""{"currentPassword":"{{TooLong}}","newPassword":"NewPass1!"}""" },
        { "/api/v1/users/me/password", "newPassword", $$"""{"currentPassword":"OldPass1!","newPassword":"{{TooLong}}"}""" },
    };

    [Theory]
    [MemberData(nameof(BodiesWithAFieldTooLong))]
    public async Task Body_FieldLongerThanAnyCredential_IsAFieldProblemAndReachesNoServiceAsync(string path, string field, string json)
    {
        using var response = await SendAsync(HttpMethod.Post, path, json);

        await AssertFieldProblemAsync(response, 400, "credential_too_long", field, $"{field} must be no longer than 1024 characters.");
        auth.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/auth/login/mobile")]
    public async Task Login_FieldsAtTheLongestCredential_ReachTheServiceAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Post, path, $$"""{"usernameOrEmail":"{{Longest}}","password":"{{Longest}}"}""");

        await auth.Received(1).LoginAsync(Longest, Longest, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_FieldsAtTheLongestCredential_ReachTheServiceAsync()
    {
        using var response = await SendAsync(
            HttpMethod.Post, "/api/v1/users/me/password", $$"""{"currentPassword":"{{Longest}}","newPassword":"{{Longest}}"}""");

        await auth.Received(1).ChangePasswordAsync(new AccessToken(CallerId, SignedIn.Stamp, SignedIn.ValidForever, IsAdmin: true, MustChangePassword: false), Longest, Longest, Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(BodiesMissingARequiredField))]
    public async Task Body_MissingOrNullRequiredField_IsABadRequestProblemAndReachesNoServiceAsync(string method, string path, string json)
    {
        using var response = await SendAsync(new HttpMethod(method), path, json);

        await AssertStatusProblemAsync(response, 400);
        auth.ReceivedCalls().Should().BeEmpty();
        adminUsers.ReceivedCalls().Should().BeEmpty();
        storageConfigs.ReceivedCalls().Should().BeEmpty();
        softDeleted.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchInteraction_OnlyStarred_IsAppliedAsync()
    {
        interactions.ApplyAsync(CallerId, OtherId, new InteractionChange(true, null, null), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(Starred: true, Liked: false, Hidden: false));

        using var response = await SendAsync(HttpMethod.Patch, $"/api/v1/assets/{OtherId}/interaction", /*lang=json,strict*/ """{"starred":true}""");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await interactions.Received(1).ApplyAsync(CallerId, OtherId, new InteractionChange(true, null, null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchAdminUser_OnlyIsDisabled_IsAppliedAsync()
    {
        using var response = await SendAsync(HttpMethod.Patch, $"/api/v1/users/{OtherId}", /*lang=json,strict*/ """{"isDisabled":true}""");

        response.StatusCode.Should().NotBe(HttpStatusCode.BadRequest);
        await adminUsers.Received(1).UpdateAsync(CallerId, OtherId, null, true, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"orphanIds":["00000000-0000-0000-0000-000000000001"]}""")]
    [InlineData(/*lang=json,strict*/ """{"all":true}""")]
    public async Task ProxyDeletions_EitherFieldAlone_IsAcceptedAsync(string json)
    {
        var sweepId = Guid.Parse("50000000-0000-0000-0000-000000000000");

        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/admin/proxy-sweeps/{sweepId}/deletions", json);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await workItems.Received(1).FindAsync(sweepId, Arg.Any<CancellationToken>());
    }
}
