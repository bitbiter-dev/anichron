using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;

namespace Anichron.API.Endpoints;

public static class AuthEndpoints
{
    internal const string RefreshTokenCookieName = "refresh_token";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Auth.Group).WithTags("Auth");

        group.MapPost(ApiPaths.Auth.Register, RegisterAsync).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<SessionResponse>()
             .ProducesValidationProblem(StatusCodes.Status409Conflict)
             .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost(ApiPaths.Auth.Login, LoginWebAsync).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<SessionResponse>()
             .Produces<SignInProblemDetails>(StatusCodes.Status401Unauthorized, EndpointResponses.ProblemContentType);
        group.MapPost(ApiPaths.Auth.LoginMobile, LoginMobileAsync).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces<SessionResponse>()
             .Produces<SignInProblemDetails>(StatusCodes.Status401Unauthorized, EndpointResponses.ProblemContentType);
        group.MapPost(ApiPaths.Auth.Refresh, RefreshAsync).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Refresh)
             .Produces<SessionResponse>()
             .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPost(ApiPaths.Auth.Logout, LogoutAsync).RequireUserAllowedWhileMustChangePassword()
             .Produces(StatusCodes.Status204NoContent);
        group.MapPost(ApiPaths.Auth.PasswordResetRequest, PasswordResetRequest).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces(StatusCodes.Status501NotImplemented);
        group.MapPost(ApiPaths.Auth.PasswordResetConfirm, PasswordResetConfirm).AllowAnonymous().RequireRateLimit(AuthRateLimitPolicies.Sensitive)
             .Produces(StatusCodes.Status501NotImplemented);

        return app;
    }

    internal static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        IAuthService auth,
        ISessionResponseMapper mapper,
        HttpContext http,
        CancellationToken ct)
    {
        var result = await auth.RegisterAsync(request.Username, request.Email, request.Password, request.InviteToken, ct);
        return await mapper.GetRegistrationResultAsync(result, http);
    }

    internal static Task<IResult> LoginWebAsync(
        LoginRequest request, IAuthService auth, ISessionResponseMapper mapper, HttpContext http, CancellationToken ct)
        => HandleLoginAsync(request, auth, mapper, http, setCookie: true, ct);

    internal static Task<IResult> LoginMobileAsync(
        LoginRequest request, IAuthService auth, ISessionResponseMapper mapper, HttpContext http, CancellationToken ct)
        => HandleLoginAsync(request, auth, mapper, http, setCookie: false, ct);

    private static async Task<IResult> HandleLoginAsync(
        LoginRequest request, IAuthService auth, ISessionResponseMapper mapper, HttpContext http, bool setCookie, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request.UsernameOrEmail, request.Password, ct);
        return await mapper.GetLoginResultAsync(result, http, setCookie);
    }

    internal static async Task<IResult> RefreshAsync(
        HttpContext http,
        IAuthService auth,
        ISessionResponseMapper mapper,
        // [FromBody] is explicit here because the request is nullable —
        // web clients send no body (token arrives via cookie), mobile clients send it in the body.
        [FromBody] RefreshRequest? request,
        CancellationToken ct)
    {
        var rawToken = http.Request.Cookies[RefreshTokenCookieName] ?? request?.RefreshToken;
        if (rawToken is null)
        {
            return ApiProblems.Problem(
                StatusCodes.Status401Unauthorized, ErrorCodes.RefreshTokenRequired, ProblemMessages.RefreshTokenRequired);
        }

        var result = await auth.RefreshAsync(rawToken, ct);
        return await mapper.GetRefreshResultAsync(result, http);
    }

    internal static async Task<IResult> LogoutAsync(
        HttpContext http, IAuthService auth, ISessionResponseMapper mapper, [FromBody] RefreshRequest? request, CancellationToken ct)
    {
        var rawToken = http.Request.Cookies[RefreshTokenCookieName] ?? request?.RefreshToken;
        mapper.ClearSessionCookies(http);
        if (rawToken is not null)
            await auth.RevokeAsync(rawToken, ct);
        return Results.NoContent();
    }

    // Not yet implemented — planned for Epic 8 (email notifications with deep links).
    private static IResult PasswordResetRequest() => Results.StatusCode(StatusCodes.Status501NotImplemented);

    private static IResult PasswordResetConfirm() => Results.StatusCode(StatusCodes.Status501NotImplemented);
}

public sealed record RegisterRequest(string Username, string Email, string Password, string InviteToken);
public sealed record LoginRequest(string UsernameOrEmail, string Password);
public sealed record RefreshRequest(string RefreshToken);

/// <summary>A new or renewed session, with the refresh token only when it is not set as a cookie.</summary>
/// <param name="AccessToken">The access token.</param>
/// <param name="ExpiresIn">The access token's remaining lifetime in whole seconds.</param>
/// <param name="User">The signed-in user.</param>
/// <param name="RefreshToken">The refresh token, for a client that keeps it itself.</param>
public sealed record SessionResponse(
    string AccessToken,
    int ExpiresIn,
    UserProfileResponse User,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RefreshToken = null);
