using Anichron.API.Infrastructure;
using Anichron.API.Services;
using System.Security.Claims;
using System.Text.Json.Serialization;

namespace Anichron.API.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Users.Group).WithTags("Users")
                       .RequireAdmin();
        group.MapPost(string.Empty, CreateUserAsync)
             .RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<AdminCreatedUserResponse>(StatusCodes.Status201Created)
             .ProducesValidationProblem(StatusCodes.Status409Conflict)
             .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost(ApiPaths.Users.PasswordReset, ResetUserPasswordAsync)
             .RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<AdminPasswordResetResponse>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapGet(string.Empty, GetUsersAsync)
             .Produces<List<AdminUserResponse>>();
        group.MapGet(ApiPaths.Users.ById, GetUserAsync)
             .Produces<AdminUserDetailResponse>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPatch(ApiPaths.Users.ById, PatchUserAsync)
             .RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<AdminUserResponse>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapDelete(ApiPaths.Users.ById, DeleteUserAsync)
             .RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces(StatusCodes.Status204NoContent)
             .Produces(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    internal static async Task<IResult> CreateUserAsync(
        CreateAdminUserRequest request,
        IAuthService auth,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        var result = await auth.AdminCreateUserAsync(request.Username, request.Email, request.IsAdmin, ct);
        return mapper.GetCreateUserResult(result);
    }

    internal static async Task<IResult> ResetUserPasswordAsync(
        Guid userId,
        ClaimsPrincipal caller,
        IAdminUserService adminUsers,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        var result = await adminUsers.ResetPasswordAsync(callerId, userId, ct);
        return mapper.GetResetPasswordResult(result);
    }

    internal static async Task<IResult> GetUsersAsync(
        IAdminUserService adminUsers,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        var users = await adminUsers.GetAllAsync(ct);
        return mapper.GetUsersResult(users);
    }

    internal static async Task<IResult> GetUserAsync(
        Guid userId,
        IAdminUserService adminUsers,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        var user = await adminUsers.GetByIdAsync(userId, ct);
        return mapper.GetUserResult(user);
    }

    internal static async Task<IResult> PatchUserAsync(
        Guid userId,
        PatchAdminUserRequest request,
        ClaimsPrincipal caller,
        IAdminUserService adminUsers,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        var result = await adminUsers.UpdateAsync(callerId, userId, request.IsAdmin, request.IsDisabled, ct);
        return mapper.GetPatchUserResult(result);
    }

    internal static async Task<IResult> DeleteUserAsync(
        Guid userId,
        ClaimsPrincipal caller,
        IAdminUserService adminUsers,
        IAdminResponseMapper mapper,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        var result = await adminUsers.DeleteAsync(callerId, userId, ct);
        return mapper.GetDeleteUserResult(result);
    }
}

public sealed record CreateAdminUserRequest(string Username, string Email, bool IsAdmin = false);
public sealed record AdminCreatedUserResponse(Guid Id, string Username, string Email, bool IsAdmin, string TemporaryPassword);
public sealed record AdminPasswordResetResponse(string TemporaryPassword);
public record AdminUserResponse(
    [property: JsonRequired] Guid Id,
    [property: JsonRequired] string Username,
    [property: JsonRequired] string Email,
    [property: JsonRequired] bool IsAdmin,
    [property: JsonRequired] bool IsDisabled,
    [property: JsonRequired] int StorageConfigCount);

public sealed record AdminUserDetailResponse : AdminUserResponse
{
    public AdminUserDetailResponse(AdminUserResponse user, int assetCount)
        : base(user)
        => AssetCount = assetCount;

    [JsonPropertyOrder(1)]
    public int AssetCount { get; }
}

public sealed record PatchAdminUserRequest(bool? IsAdmin = null, bool? IsDisabled = null);
