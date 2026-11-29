using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class AdminStorageConfigEndpointsTests
{
    // ==========================================================================
    // GetStorageConfigsAsync
    // ==========================================================================

    [Fact]
    public async Task GetStorageConfigsAsync_CallsServiceAndReturnsMapperResult()
    {
        var service = Substitute.For<IAdminStorageConfigService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var userId = Guid.NewGuid();
        var serviceResult = new List<UserStorageConfig>();
        var expected = Results.Ok(serviceResult);
        service.GetByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetStorageConfigsResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.GetStorageConfigsAsync(userId, service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).GetByUserIdAsync(userId, Arg.Any<CancellationToken>());
        mapper.Received(1).GetStorageConfigsResult(serviceResult);
    }

    // ==========================================================================
    // CreateStorageConfigAsync
    // ==========================================================================

    [Fact]
    public async Task CreateStorageConfigAsync_CallsServiceWithUserIdAndRootPathAndReturnsMapperResult()
    {
        var service = Substitute.For<IAdminStorageConfigService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var userId = Guid.NewGuid();
        var req = new CreateStorageConfigRequest("/data/originals/mira/photos");
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = userId, RootPath = "/data/originals/mira/photos" };
        ServiceResult<UserStorageConfig, IAddStorageConfigError> serviceResult = config;
        var expected = Results.Created("/some/location", config);
        service.AddAsync(userId, "/data/originals/mira/photos", Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetCreateStorageConfigResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.CreateStorageConfigAsync(userId, req, service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).AddAsync(userId, "/data/originals/mira/photos", Arg.Any<CancellationToken>());
        mapper.Received(1).GetCreateStorageConfigResult(serviceResult);
    }

    // ==========================================================================
    // DeleteStorageConfigAsync
    // ==========================================================================

    [Fact]
    public async Task DeleteStorageConfigAsync_CallsServiceWithUserIdAndConfigIdAndReturnsMapperResult()
    {
        var service = Substitute.For<IAdminStorageConfigService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var userId = Guid.NewGuid();
        var configId = Guid.NewGuid();
        const bool serviceResult = true;
        var expected = Results.NoContent();
        service.DeleteAsync(userId, configId, Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetDeleteStorageConfigResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.DeleteStorageConfigAsync(userId, configId, service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).DeleteAsync(userId, configId, Arg.Any<CancellationToken>());
        mapper.Received(1).GetDeleteStorageConfigResult(serviceResult);
    }
}
