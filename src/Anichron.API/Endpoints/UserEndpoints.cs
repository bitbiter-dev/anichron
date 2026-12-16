using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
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
        group.MapPut(ApiPaths.Users.Language, SetLanguageAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .ProducesValidationProblem()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPut(ApiPaths.Users.Opening, SetOpeningAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .Produces(StatusCodes.Status404NotFound);
        group.MapPut(ApiPaths.Users.Reactions, SetReactionsAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .Produces(StatusCodes.Status404NotFound);
        group.MapPut(ApiPaths.Users.YearChange, SetYearChangeAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .Produces(StatusCodes.Status404NotFound);
        group.MapPut(ApiPaths.Users.Glass, SetGlassAsync)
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

    internal static Task<IResult> SetLanguageAsync(
        SetLanguageRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
    {
        if (req.Language is { } tag && (tag.Length > User.LanguageMaxLength || !LanguageTag().IsMatch(tag)))
            return Task.FromResult<IResult>(ApiProblems.InvalidField(ErrorCodes.InvalidLanguage, "language", "language must be a language tag, such as de-CH, or null."));

        return SetAsync(user, userId => profiles.SetLanguageAsync(userId, req.Language, ct));
    }

    internal static Task<IResult> SetOpeningAsync(
        SetOpeningRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
        => SetAsync(user, userId => profiles.SetOpeningAsync(userId, req.Enabled, ct));

    internal static Task<IResult> SetReactionsAsync(
        SetReactionsRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
        => SetAsync(user, userId => profiles.SetReactionsAsync(userId, req.Enabled, ct));

    internal static Task<IResult> SetYearChangeAsync(
        SetYearChangeRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
        => SetAsync(user, userId => profiles.SetYearChangeAsync(userId, req.Enabled, ct));

    internal static Task<IResult> SetGlassAsync(
        SetGlassRequest req,
        ClaimsPrincipal user,
        IProfileService profiles,
        CancellationToken ct)
    {
        if (req.Glass is { } glass && !Glass.Accepts(glass.Blur, glass.Opacity))
        {
            return Task.FromResult<IResult>(ApiProblems.InvalidField(ErrorCodes.InvalidGlass, "glass",
                "glass must be null, or a blur and an opacity within their limits and on their steps."));
        }

        return SetAsync(user, userId => profiles.SetGlassAsync(userId, req.Glass?.ToGlass(), ct));
    }

    private static async Task<IResult> SetAsync(ClaimsPrincipal user, Func<Guid, Task<bool>> set)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        return await set(userId) ? Results.NoContent() : Results.NotFound();
    }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record UserProfileResponse(
    Guid Id, string Username, string Email, bool IsAdmin, bool MustChangePassword, bool HasStorageConfig, string? Language,
    bool StoryOpeningEnabled, bool StoryReactionsEnabled, bool StoryYearChangeEnabled, GlassValue? Glass);
public sealed record SetLanguageRequest([property: MaxLength(User.LanguageMaxLength)] string? Language);
public sealed record SetOpeningRequest([property: JsonRequired] bool Enabled);
public sealed record SetReactionsRequest([property: JsonRequired] bool Enabled);
public sealed record SetYearChangeRequest([property: JsonRequired] bool Enabled);
public sealed record SetGlassRequest(GlassValue? Glass);
public sealed record GlassValue([property: JsonRequired] int Blur, [property: JsonRequired] decimal Opacity)
{
    internal static GlassValue? Of(Glass? glass) => glass is null ? null : new(glass.Blur, glass.Opacity);

    internal Glass ToGlass() => new(Blur, Opacity);
}
