using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Domain;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using static Anichron.API.Tests.Unit.Endpoints.ProblemAssertions;
using static Anichron.API.Tests.Unit.Services.ServiceResults;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class AdminErrorContractTests
{
    private const string UsersPath = "/api/v1/users";

    private static readonly Guid AdminId = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid TargetId = new("bbbbbbbb-0000-0000-0000-000000000002");

    private readonly IAuthService auth = Substitute.For<IAuthService>();
    private readonly IAdminUserService adminUsers = Substitute.For<IAdminUserService>();
    private readonly IAdminStorageConfigService adminStorageConfigs = Substitute.For<IAdminStorageConfigService>();

    private Task<AuthenticatedTestApp> StartAsync()
        => AuthenticatedTestApp.StartAsync(
            api => api.MapAdminEndpoints(),
            services =>
            {
                services.AddSingleton(auth);
                services.AddSingleton(adminUsers);
                services.AddSingleton(adminStorageConfigs);
                services.AddSingleton(Substitute.For<IAdminResetService>());
                services.AddSingleton<IAdminResponseMapper, AdminResponseMapper>();
            });

    private static async Task<HttpResponseMessage> SendAsAdminAsync(
        AuthenticatedTestApp app, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Add(AuthenticatedTestApp.UserHeader, AdminId.ToString());
        request.Headers.Add(AuthenticatedTestApp.AdminHeader, "true");
        return await app.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(typeof(InvalidUsername), 422, "invalid_username", "username", "Username must be 3–32 characters and may only contain letters, digits, underscores, and hyphens.")]
    [InlineData(typeof(InvalidEmail), 422, "invalid_email", "email", "The provided email address is not valid.")]
    [InlineData(typeof(UsernameTaken), 409, "username_taken", "username", "Username is already taken.")]
    [InlineData(typeof(EmailTaken), 409, "email_taken", "email", "An account with this email already exists.")]
    public async Task CreateUser_FieldRejected_IsAValidationProblemOnThatFieldAsync(
        Type errorType, int status, string code, string field, string detail)
    {
        var error = NewError<IAdminCreateUserError>(errorType);
        auth.AdminCreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(ServiceResult.Fail<AdminCreatedUser, IAdminCreateUserError>(error));
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(
            app, HttpMethod.Post, UsersPath, new { username = "alice", email = "alice@example.com" });

        await AssertFieldProblemAsync(response, status, code, field, detail);
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"username":"alice","email":"alice@example.com"}""", false)]
    [InlineData(/*lang=json,strict*/ """{"username":"alice","email":"alice@example.com","isAdmin":false}""", false)]
    [InlineData(/*lang=json,strict*/ """{"username":"alice","email":"alice@example.com","isAdmin":true}""", true)]
    public async Task CreateUser_AdminFlag_ReachesTheServiceAndComesBackAsync(string body, bool isAdmin)
    {
        auth.AdminCreateUserAsync("alice", "alice@example.com", isAdmin, Arg.Any<CancellationToken>())
            .Returns(new AdminCreatedUser(TargetId, "alice", "alice@example.com", isAdmin, "TempPass=="));
        await using var app = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, UsersPath)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(AuthenticatedTestApp.UserHeader, AdminId.ToString());
        request.Headers.Add(AuthenticatedTestApp.AdminHeader, "true");

        using var response = await app.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(TestContext.Current.CancellationToken);
        created.GetProperty("isAdmin").GetBoolean().Should().Be(isAdmin);
    }

    [Fact]
    public async Task PatchUser_Self_Is403CannotModifySelfAsync()
    {
        adminUsers.UpdateAsync(AdminId, TargetId, Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>())
            .Returns(new CannotModifySelf());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Patch, $"{UsersPath}/{TargetId}", new { isAdmin = false });

        await AssertProblemAsync(response, 403, "cannot_modify_self", "You cannot modify your own account.");
    }

    [Fact]
    public async Task DeleteUser_Self_Is403CannotModifySelfAsync()
    {
        adminUsers.DeleteAsync(AdminId, TargetId, Arg.Any<CancellationToken>())
            .Returns(new CannotModifySelf());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Delete, $"{UsersPath}/{TargetId}");

        await AssertProblemAsync(response, 403, "cannot_modify_self", "You cannot modify your own account.");
    }

    [Theory]
    [InlineData(typeof(PathInvalid), 422, "path_invalid", "The root path must be an absolute path to a folder inside /data/originals.")]
    [InlineData(typeof(PathAlreadyAssigned), 409, "path_already_assigned", "This root path is already assigned to a storage config.")]
    [InlineData(typeof(PathOverlaps), 409, "path_overlaps", "The root path contains, or is contained by, an existing storage config.")]
    public async Task CreateStorageConfig_PathRejected_IsAValidationProblemOnRootPathAsync(
        Type errorType, int status, string code, string detail)
    {
        var error = NewError<IAddStorageConfigError>(errorType);
        adminStorageConfigs.AddAsync(TargetId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(ServiceResult.Fail<UserStorageConfig, IAddStorageConfigError>(error));
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(
            app, HttpMethod.Post, $"{UsersPath}/{TargetId}/storage-configs", new { rootPath = "/data/originals/alice" });

        await AssertFieldProblemAsync(response, status, code, "rootPath", detail);
    }

    [Fact]
    public async Task PatchUser_UnknownUser_Is404Async()
    {
        adminUsers.UpdateAsync(AdminId, TargetId, Arg.Any<bool?>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>())
            .Returns(new UserNotFound());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Patch, $"{UsersPath}/{TargetId}", new { isAdmin = false });

        await AssertStatusProblemAsync(response, 404);
    }

    [Fact]
    public async Task DeleteUser_UnknownUser_Is404Async()
    {
        adminUsers.DeleteAsync(AdminId, TargetId, Arg.Any<CancellationToken>()).Returns(new UserNotFound());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Delete, $"{UsersPath}/{TargetId}");

        await AssertStatusProblemAsync(response, 404);
    }

    [Fact]
    public async Task CreateStorageConfig_UnknownUser_Is404Async()
    {
        adminStorageConfigs.AddAsync(TargetId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new UserNotFound());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(
            app, HttpMethod.Post, $"{UsersPath}/{TargetId}/storage-configs", new { rootPath = "/data/originals/alice" });

        await AssertStatusProblemAsync(response, 404);
    }
}
