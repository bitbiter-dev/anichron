using Anichron.API.Endpoints.Admin;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;

namespace Anichron.API.Tests.Unit.Endpoints.Admin;

public sealed class AdminUserEndpointsTests
{
    // ==========================================================================
    // GetUsersAsync
    // ==========================================================================

    [Fact]
    public async Task GetUsersAsync_CallsServiceAndReturnsMapperResult()
    {
        var service = Substitute.For<IAdminUserService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var users = new List<User>();
        var expected = Results.Ok(users);
        service.GetAllAsync(Arg.Any<CancellationToken>()).Returns(users);
        mapper.GetUsersResult(users).Returns(expected);

        var result = await AdminEndpoints.GetUsersAsync(service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
    }

    // ==========================================================================
    // GetUserAsync
    // ==========================================================================

    [Fact]
    public async Task GetUserAsync_PassesUserIdToServiceAndReturnsMapperResult()
    {
        var service = Substitute.For<IAdminUserService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var userId = Guid.NewGuid();
        var user = new AdminUserDetail(new User { SecurityStamp = Guid.Empty, Id = userId }, 3);
        var expected = Results.Ok(user);
        service.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(user);
        mapper.GetUserResult(user).Returns(expected);

        var result = await AdminEndpoints.GetUserAsync(userId, service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
    }

    // ==========================================================================
    // PatchUserAsync
    // ==========================================================================

    [Fact]
    public async Task PatchUserAsync_PassesCallerAndTargetIdsAndReturnsMappedResult()
    {
        var service = Substitute.For<IAdminUserService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var callerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var req = new PatchAdminUserRequest(IsAdmin: true, IsDisabled: null);
        ServiceResult<User, IUpdateUserError> serviceResult = new User { SecurityStamp = Guid.Empty, Id = targetId, StorageConfigs = [] };
        var expected = Results.Ok();
        service.UpdateAsync(callerId, targetId, true, null, Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetPatchUserResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.PatchUserAsync(
            targetId, req, SignedIn.Token(callerId), service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).UpdateAsync(callerId, targetId, true, null, Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // DeleteUserAsync
    // ==========================================================================

    [Fact]
    public async Task DeleteUserAsync_PassesCallerAndTargetIdsAndReturnsMappedResult()
    {
        var service = Substitute.For<IAdminUserService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var callerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        IDeleteUserError? serviceResult = null;
        var expected = Results.NoContent();
        service.DeleteAsync(callerId, targetId, Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetDeleteUserResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.DeleteUserAsync(
            targetId, SignedIn.Token(callerId), service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).DeleteAsync(callerId, targetId, Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // ResetUserPasswordAsync
    // ==========================================================================

    [Fact]
    public async Task ResetUserPasswordAsync_PassesCallerAndTargetIdsAndReturnsMappedResult()
    {
        var service = Substitute.For<IAdminUserService>();
        var mapper = Substitute.For<IAdminResponseMapper>();
        var callerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        ServiceResult<string, IResetPasswordError> serviceResult = "meteor-dragon-slash";
        var expected = Results.Ok();
        service.ResetPasswordAsync(callerId, targetId, Arg.Any<CancellationToken>()).Returns(serviceResult);
        mapper.GetResetPasswordResult(serviceResult).Returns(expected);

        var result = await AdminEndpoints.ResetUserPasswordAsync(
            targetId, SignedIn.Token(callerId), service, mapper, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await service.Received(1).ResetPasswordAsync(callerId, targetId, Arg.Any<CancellationToken>());
    }
}
