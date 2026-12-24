using Anichron.API.Endpoints.Admin;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Anichron.API.Tests.Unit.Endpoints.Admin;

public sealed class AdminResponseMapperTests
{
    private static AdminResponseMapper CreateTestee()
        => new(Options.Create(new UsernamePolicy()), Options.Create(new PasswordPolicy()));

    // ==========================================================================
    // GetCreateUserResult
    // ==========================================================================

    [Fact]
    public void GetCreateUserResult_Success_Returns201WithLocationAndBody()
    {
        var userId = Guid.NewGuid();
        var created = new AdminCreatedUser(userId, "alice", "alice@example.com", true, "TempPass==");
        var testee = CreateTestee();

        var result = testee.GetCreateUserResult(created);

        var ok = result.Should()
            .BeOfType<Microsoft.AspNetCore.Http.HttpResults.Created<AdminCreatedUserResponse>>().Subject;
        ok.StatusCode.Should().Be(201);
        ok.Location.Should().Contain(userId.ToString());
        ok.Value.Should().Be(new AdminCreatedUserResponse(userId, "alice", "alice@example.com", true, "TempPass=="));
    }

    // ==========================================================================
    // GetResetPasswordResult
    // ==========================================================================

    [Fact]
    public void GetResetPasswordResult_UnknownUser_Returns404()
    {
        var testee = CreateTestee();

        var result = testee.GetResetPasswordResult(new UserNotFound());

        result.Should().BeAssignableTo<IStatusCodeHttpResult>()
            .Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public void GetResetPasswordResult_Success_Returns200WithTemporaryPassword()
    {
        var testee = CreateTestee();

        var result = testee.GetResetPasswordResult("meteor-dragon-slash");

        var ok = result.Should()
            .BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<AdminPasswordResetResponse>>().Subject;
        ok.StatusCode.Should().Be(200);
        ok.Value.Should().Be(new AdminPasswordResetResponse("meteor-dragon-slash"));
    }

    // ==========================================================================
    // GetUsersResult
    // ==========================================================================

    [Fact]
    public void GetUsersResult_EmptyList_Returns200WithEmptyCollection()
    {
        var testee = CreateTestee();

        var result = testee.GetUsersResult([]);

        result.Should().BeAssignableTo<IStatusCodeHttpResult>().Which.StatusCode.Should().Be(200);
    }

    [Fact]
    public void GetUsersResult_WithUsers_Returns200WithMappedResponses()
    {
        var testee = CreateTestee();
        var userId = new Guid("11111111-0000-0000-0000-000000000001");
        var user = new User
        {
            SecurityStamp = Guid.Empty,
            Id = userId,
            Username = "alice",
            Email = "alice@example.com",
            IsAdmin = true,
            IsDisabled = false,
            StorageConfigs = [new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid(), IsDisabled = true }, new() { Id = Guid.NewGuid() }],
        };

        var ok = testee.GetUsersResult([user])
            .Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<List<AdminUserResponse>>>().Subject;

        ok.StatusCode.Should().Be(200);
        ok.Value.Should().ContainSingle(r =>
            r.Id == userId &&
            r.Username == "alice" &&
            r.Email == "alice@example.com" &&
            r.IsAdmin &&
            !r.IsDisabled &&
            r.StorageConfigCount == 2);
    }

    // ==========================================================================
    // GetUserResult
    // ==========================================================================

    [Fact]
    public void GetUserResult_NullUser_Returns404()
    {
        var testee = CreateTestee();

        var result = testee.GetUserResult(null);

        result.Should().BeAssignableTo<IStatusCodeHttpResult>().Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public void GetUserResult_UserFound_Returns200WithMappedResponse()
    {
        var testee = CreateTestee();
        var userId = new Guid("22222222-0000-0000-0000-000000000002");
        var user = new User
        {
            SecurityStamp = Guid.Empty,
            Id = userId,
            Username = "bob",
            Email = "bob@example.com",
            IsAdmin = false,
            IsDisabled = true,
            StorageConfigs = [new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid(), IsDisabled = true }],
        };

        var ok = testee.GetUserResult(new AdminUserDetail(user, 7))
            .Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<AdminUserDetailResponse>>().Subject;

        ok.StatusCode.Should().Be(200);
        ok.Value.Should().Be(new AdminUserDetailResponse(new AdminUserResponse(userId, "bob", "bob@example.com", false, true, 1), 7));
    }

    // ==========================================================================
    // GetPatchUserResult
    // ==========================================================================

    [Fact]
    public void GetPatchUserResult_Success_Returns200WithMappedUser()
    {
        var testee = CreateTestee();
        var userId = new Guid("33333333-0000-0000-0000-000000000003");
        var user = new User
        {
            SecurityStamp = Guid.Empty,
            Id = userId,
            Username = "carol",
            Email = "carol@example.com",
            IsAdmin = true,
            IsDisabled = false,
            StorageConfigs = [],
        };

        var ok = testee.GetPatchUserResult(user)
            .Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<AdminUserResponse>>().Subject;

        ok.StatusCode.Should().Be(200);
        ok.Value.Should().Be(new AdminUserResponse(userId, "carol", "carol@example.com", true, false, 0));
    }

    // ==========================================================================
    // GetDeleteUserResult
    // ==========================================================================

    [Fact]
    public void GetDeleteUserResult_Success_Returns204()
    {
        var testee = CreateTestee();

        var result = testee.GetDeleteUserResult(null);

        result.Should().BeAssignableTo<IStatusCodeHttpResult>().Which.StatusCode.Should().Be(204);
    }

    // ==========================================================================
    // GetAddStorageConfigProblem
    // ==========================================================================

    [Fact]
    public void GetAddStorageConfigProblem_UnknownUser_Returns404()
        => CreateTestee().GetAddStorageConfigProblem(new UserNotFound())
            .Should().BeAssignableTo<IStatusCodeHttpResult>().Which.StatusCode.Should().Be(404);

    [Fact]
    public void GetAddStorageConfigProblem_PathOverlaps_Returns409()
        => CreateTestee().GetAddStorageConfigProblem(new PathOverlaps())
            .Should().BeAssignableTo<IStatusCodeHttpResult>().Which.StatusCode.Should().Be(409);
}
