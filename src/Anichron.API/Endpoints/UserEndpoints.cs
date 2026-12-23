using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using System.ComponentModel.DataAnnotations;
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
             .Produces<SignInValidationProblemDetails>(StatusCodes.Status400BadRequest, EndpointResponses.ProblemContentType)
             .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPut(ApiPaths.Users.Language, SetLanguageAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .ProducesValidationProblem()
             .Produces(StatusCodes.Status404NotFound);
        group.MapSetEnabled(ApiPaths.Users.Opening, static (profiles, userId, enabled, ct) => profiles.SetOpeningAsync(userId, enabled, ct));
        group.MapSetEnabled(ApiPaths.Users.Reactions, static (profiles, userId, enabled, ct) => profiles.SetReactionsAsync(userId, enabled, ct));
        group.MapSetEnabled(ApiPaths.Users.YearChange, static (profiles, userId, enabled, ct) => profiles.SetYearChangeAsync(userId, enabled, ct));
        group.MapPut(ApiPaths.Users.Glass, SetGlassAsync)
             .RequireUser()
             .Produces(StatusCodes.Status204NoContent)
             .ProducesValidationProblem()
             .Produces(StatusCodes.Status404NotFound);
        return app;
    }

    internal static async Task<IResult> GetMeAsync(
        AccessToken caller,
        IUserRepository users,
        IUserProfiles profiles,
        CancellationToken ct)
    {
        var found = await users.FindByIdAsync(caller.UserId, ct);
        if (found is null)
            return Results.NotFound();

        return Results.Ok(await profiles.OfAsync(found, ct));
    }

    internal static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest req,
        AccessToken caller,
        HttpContext http,
        IAuthService auth,
        ISessionResponseMapper mapper,
        CancellationToken ct)
    {
        if (CredentialFields.FirstTooLong(("currentPassword", req.CurrentPassword), ("newPassword", req.NewPassword)) is { } tooLong)
            return tooLong;

        var result = await auth.ChangePasswordAsync(caller, req.CurrentPassword, req.NewPassword, ct);
        return await mapper.GetChangePasswordResultAsync(result, http);
    }

    internal static Task<IResult> SetLanguageAsync(
        SetLanguageRequest req,
        AccessToken caller,
        IProfileService profiles,
        CancellationToken ct)
    {
        if (req.Language is { } tag && (tag.Length > User.LanguageMaxLength || !LanguageTag().IsMatch(tag)))
            return Task.FromResult<IResult>(ApiProblems.InvalidField(ErrorCodes.InvalidLanguage, "language", "language must be a language tag, such as de-CH, or null."));

        return SetAsync(caller, userId => profiles.SetLanguageAsync(userId, req.Language, ct));
    }

    private static void MapSetEnabled(this RouteGroupBuilder group, string path, SetEnabled set)
        => group.MapPut(path, SetEnabledHandlerFor(set))
                .RequireUser()
                .Produces(StatusCodes.Status204NoContent)
                .Produces(StatusCodes.Status404NotFound);

    internal static SetEnabledHandler SetEnabledHandlerFor(SetEnabled set)
        => (req, caller, profiles, ct) => SetAsync(caller, userId => set(profiles, userId, req.Enabled, ct));

    internal static Task<IResult> SetGlassAsync(
        SetGlassRequest req,
        AccessToken caller,
        IProfileService profiles,
        CancellationToken ct)
    {
        if (req.Glass is { } glass && !Glass.Accepts(glass.Blur, glass.Opacity))
        {
            return Task.FromResult<IResult>(ApiProblems.InvalidField(ErrorCodes.InvalidGlass, "glass",
                "glass must be null, or a blur and an opacity within their limits and on their steps."));
        }

        return SetAsync(caller, userId => profiles.SetGlassAsync(userId, req.Glass?.ToGlass(), ct));
    }

    private static async Task<IResult> SetAsync(AccessToken caller, Func<Guid, Task<bool>> set)
        => await set(caller.UserId) ? Results.NoContent() : Results.NotFound();
}

public sealed record ChangePasswordRequest(
    [property: MaxLength(AppDefaults.Credential.MaxLength)] string CurrentPassword,
    [property: MaxLength(AppDefaults.Credential.MaxLength)] string NewPassword);
public sealed record UserProfileResponse(
    Guid Id, string Username, string Email, bool IsAdmin, bool MustChangePassword, bool HasStorageConfig, string? Language,
    bool StoryOpeningEnabled, bool StoryReactionsEnabled, bool StoryYearChangeEnabled, GlassValue? Glass);
public sealed record SetLanguageRequest([property: MaxLength(User.LanguageMaxLength)] string? Language);
public sealed record SetEnabledRequest([property: JsonRequired] bool Enabled);
internal delegate Task<bool> SetEnabled(IProfileService profiles, Guid userId, bool enabled, CancellationToken ct);
internal delegate Task<IResult> SetEnabledHandler(SetEnabledRequest req, AccessToken caller, IProfileService profiles, CancellationToken ct);
public sealed record SetGlassRequest(GlassValue? Glass);
public sealed record GlassValue([property: JsonRequired] int Blur, [property: JsonRequired] decimal Opacity)
{
    internal static GlassValue? Of(Glass? glass) => glass is null ? null : new(glass.Blur, glass.Opacity);

    internal Glass ToGlass() => new(Blur, Opacity);
}
