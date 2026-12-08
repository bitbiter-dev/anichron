using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace Anichron.API.Endpoints;

public static partial class UserEndpoints
{
    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8}){0,3}\z", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex LanguageTag();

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
        group.MapPut(ApiPaths.Users.Language, SetLanguageAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .ProducesValidationProblem()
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

    internal static async Task<IResult> SetLanguageAsync(
        SetLanguageRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        if (req.Language is { } tag && (tag.Length > User.LanguageMaxLength || !LanguageTag().IsMatch(tag)))
            return ApiProblems.InvalidField(ErrorCodes.InvalidLanguage, "language", "language must be a language tag, such as de-CH, or null.");

        return await profiles.SetLanguageAsync(userId, req.Language, ct)
            ? Results.NoContent()
            : Results.NotFound();
    }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record UserProfileResponse(
    Guid Id, string Username, string Email, bool IsAdmin, bool MustChangePassword, bool HasStorageConfig, string? Language);
public sealed record UserPreferencesResponse(bool StoryYearTransitionEnabled);
public sealed record PatchUserPreferencesRequest(bool? StoryYearTransitionEnabled = null);
public sealed record SetLanguageRequest([property: MaxLength(User.LanguageMaxLength)] string? Language);
