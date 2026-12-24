using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core.Domain;
using Microsoft.Extensions.Options;

namespace Anichron.API.Endpoints.Admin;

public interface IAdminResponseMapper
{
    IResult GetCreateUserResult(ServiceResult<AdminCreatedUser, IAdminCreateUserError> result);
    IResult GetResetPasswordResult(ServiceResult<string, IResetPasswordError> result);
    IResult GetUsersResult(List<User> users);
    IResult GetUserResult(AdminUserDetail? detail);
    IResult GetPatchUserResult(ServiceResult<User, IUpdateUserError> result);
    IResult GetDeleteUserResult(IDeleteUserError? error);
    IResult GetAddStorageConfigProblem(IAddStorageConfigError error);
}

public sealed class AdminResponseMapper(
    IOptions<UsernamePolicy> usernamePolicy,
    IOptions<PasswordPolicy> passwordPolicy) : IAdminResponseMapper
{
    private readonly ServiceProblems problems = new(usernamePolicy.Value, passwordPolicy.Value, ServiceProblems.Fields.Password);

    public IResult GetCreateUserResult(ServiceResult<AdminCreatedUser, IAdminCreateUserError> result)
        => result.Match(
            created => Results.Created(
                ApiPaths.Users.UserLocation(created.Id),
                new AdminCreatedUserResponse(created.Id, created.Username, created.Email, created.IsAdmin, created.TemporaryPassword)),
            error => error.Accept(problems));

    public IResult GetResetPasswordResult(ServiceResult<string, IResetPasswordError> result)
        => result.Match(
            temporaryPassword => Results.Ok(new AdminPasswordResetResponse(temporaryPassword)),
            error => error.Accept(problems));

    public IResult GetUsersResult(List<User> users)
        => Results.Ok(users.ConvertAll(ToAdminUserResponse));

    public IResult GetUserResult(AdminUserDetail? detail)
        => detail is null ? Results.NotFound() : Results.Ok(ToAdminUserDetailResponse(detail));

    public IResult GetPatchUserResult(ServiceResult<User, IUpdateUserError> result)
        => result.Match(user => Results.Ok(ToAdminUserResponse(user)), error => error.Accept(problems));

    public IResult GetDeleteUserResult(IDeleteUserError? error)
        => error is null ? Results.NoContent() : error.Accept(problems);

    public IResult GetAddStorageConfigProblem(IAddStorageConfigError error) => error.Accept(problems);

    private static AdminUserResponse ToAdminUserResponse(User user)
        => new(user.Id, user.Username, user.Email, user.IsAdmin, user.IsDisabled, EnabledStorageConfigCount(user));

    private static AdminUserDetailResponse ToAdminUserDetailResponse(AdminUserDetail detail)
        => new(ToAdminUserResponse(detail.User), detail.AssetCount);

    private static int EnabledStorageConfigCount(User user)
        => user.StorageConfigs.Count(c => !c.IsDisabled);
}
