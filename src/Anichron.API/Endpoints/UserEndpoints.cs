using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Anichron.API.Endpoints;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Users.Group).WithTags("Users");
        group.MapGet(ApiPaths.Users.Me, GetMeAsync)
             .RequireUserAllowedWhileMustChangePassword()
             .Produces<UserProfileResponse>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPost(ApiPaths.Users.ChangePassword, ChangePasswordAsync)
             .RequireUserAllowedWhileMustChangePassword()
             .RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<SessionResponse>()
             .ProducesValidationProblem()
             .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapGet(ApiPaths.Users.Preferences, GetPreferencesAsync)
             .RequireUser()
             .Produces<UserPreferencesResponse>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPatch(ApiPaths.Users.Preferences, PatchPreferencesAsync)
             .RequireUser()
             .Produces<UserPreferencesResponse>()
             .Produces(StatusCodes.Status404NotFound);
        return app;
    }

    internal static async Task<IResult> GetMeAsync(
        ClaimsPrincipal user,
        IUserRepository users,
        IUserProfiles profiles,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var found = await users.FindByIdAsync(userId, ct);
        if (found is null)
            return Results.NotFound();

        return Results.Ok(await profiles.OfAsync(found, ct));
    }

    internal static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest req,
        ClaimsPrincipal user,
        HttpContext http,
        IAuthService auth,
        ISessionResponseMapper mapper,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var result = await auth.ChangePasswordAsync(userId, req.CurrentPassword, req.NewPassword, ct);
        return await mapper.GetChangePasswordResultAsync(result, http);
    }

    internal static async Task<IResult> GetPreferencesAsync(
        ClaimsPrincipal user,
        IUserRepository users,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var found = await users.FindByIdAsync(userId, ct);
        if (found is null)
            return Results.NotFound();

        return Results.Ok(new UserPreferencesResponse(found.StoryYearTransitionEnabled));
    }

    internal static async Task<IResult> PatchPreferencesAsync(
        PatchUserPreferencesRequest req,
        ClaimsPrincipal user,
        IUserRepository users,
        [FromServices] IUnitOfWork unitOfWork,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var found = await users.FindByIdAsync(userId, ct);
        if (found is null)
            return Results.NotFound();

        if (req.StoryYearTransitionEnabled.HasValue)
            found.StoryYearTransitionEnabled = req.StoryYearTransitionEnabled.Value;

        await unitOfWork.SaveChangesAsync(ct);
        return Results.Ok(new UserPreferencesResponse(found.StoryYearTransitionEnabled));
    }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record UserProfileResponse(
    Guid Id, string Username, string Email, bool IsAdmin, bool MustChangePassword, bool HasStorageConfig);
public sealed record UserPreferencesResponse(bool StoryYearTransitionEnabled);
public sealed record PatchUserPreferencesRequest(bool? StoryYearTransitionEnabled = null);
