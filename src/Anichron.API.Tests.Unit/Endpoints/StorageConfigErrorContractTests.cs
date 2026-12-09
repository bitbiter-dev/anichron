using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using static Anichron.API.Tests.Unit.Endpoints.ProblemAssertions;
using static Anichron.API.Tests.Unit.Services.ServiceResults;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class StorageConfigErrorContractTests
{
    private const string ConfigsPath = "/api/v1/admin/storage-configs";
    private const string Stopping = "The storage config is stopping; try again once its running work has ended.";

    private static readonly Guid AdminId = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid TargetId = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid ConfigId = new("cccccccc-0000-0000-0000-000000000003");

    private readonly IAdminStorageConfigService service = Substitute.For<IAdminStorageConfigService>();
    private readonly IStorageConfigStopper stopper = Substitute.For<IStorageConfigStopper>();
    private readonly IUserRepository users = Substitute.For<IUserRepository>();

    private Task<AuthenticatedTestApp> StartAsync()
        => AuthenticatedTestApp.StartAsync(
            api => api.MapStorageConfigEndpoints(),
            services =>
            {
                services.AddSingleton(service);
                services.AddSingleton(stopper);
                services.AddSingleton(users);
                services.AddSingleton(Substitute.For<IUserStorageConfigRepository>());
                services.AddSingleton(Substitute.For<IWorkItemReader>());
                services.AddSingleton(Substitute.For<IWorkerPresenceReader>());
                services.AddSingleton(Substitute.For<IClock>());
                services.AddSingleton(Substitute.For<IWorkQueue>());
                services.AddScoped<StorageConfigRowReader>();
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

    private static object AddBody => new { userId = TargetId, rootPath = "/data/originals/alice" };

    [Theory]
    [InlineData(typeof(PathInvalid), 422, "path_invalid", "The root path must be an absolute path to a folder inside /data/originals.")]
    [InlineData(typeof(PathAlreadyAssigned), 409, "path_already_assigned", "This root path is already assigned to a storage config.")]
    [InlineData(typeof(PathOverlaps), 409, "path_overlaps", "The root path contains, or is contained by, an existing storage config.")]
    public async Task Add_PathRejected_IsAValidationProblemOnRootPathAsync(Type errorType, int status, string code, string detail)
    {
        var error = NewError<IAddStorageConfigError>(errorType);
        service.AddAsync(TargetId, "/data/originals/alice", AdminId, Arg.Any<CancellationToken>())
            .Returns(ServiceResult.Fail<UserStorageConfig, IAddStorageConfigError>(error));
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Post, ConfigsPath, AddBody);

        await AssertFieldProblemAsync(response, status, code, "rootPath", detail);
    }

    [Fact]
    public async Task Add_UnknownUser_Is404Async()
    {
        service.AddAsync(TargetId, Arg.Any<string>(), AdminId, Arg.Any<CancellationToken>()).Returns(new UserNotFound());
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Post, ConfigsPath, AddBody);

        await AssertStatusProblemAsync(response, 404);
    }

    [Fact]
    public async Task List_UnknownUser_Is404Async()
    {
        users.FindByIdAsync(TargetId, Arg.Any<CancellationToken>()).Returns((User?)null);
        await using var app = await StartAsync();

        using var response = await SendAsAdminAsync(app, HttpMethod.Get, $"{ConfigsPath}?userId={TargetId}");

        await AssertStatusProblemAsync(response, 404);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("enable")]
    [InlineData("")]
    public async Task StoppingConfig_Is409StorageConfigStoppingAsync(string action)
    {
        stopper.StopAsync(ConfigId, Arg.Any<StopAction>(), Arg.Any<CancellationToken>()).Returns(StopOutcome.Refused);
        stopper.EnableAsync(ConfigId, Arg.Any<CancellationToken>()).Returns(EnableOutcome.Refused);
        await using var app = await StartAsync();

        using var response = action.Length == 0
            ? await SendAsAdminAsync(app, HttpMethod.Delete, $"{ConfigsPath}/{ConfigId}")
            : await SendAsAdminAsync(app, HttpMethod.Post, $"{ConfigsPath}/{ConfigId}/{action}");

        await AssertProblemAsync(response, 409, "storage_config_stopping", Stopping);
    }
}
