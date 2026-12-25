using Microsoft.AspNetCore.Http.HttpResults;
using System.Reflection;
using static System.Globalization.CultureInfo;

namespace Anichron.API.Infrastructure;

/// <summary>Failures as Problem Details: a stable <c>code</c> extension, and the English text in <c>detail</c>.</summary>
internal static class ApiProblems
{
    internal const string CodeExtension = "code";
    internal const string TriesLeftExtension = "triesLeft";

    /// <summary>A failure, which may also say how many wrong sign-in tries its name has left.</summary>
    /// <param name="statusCode">The response status.</param>
    /// <param name="code">The failure's code.</param>
    /// <param name="detail">The English text.</param>
    /// <param name="triesLeft">The tries left, or null when the failure does not count them.</param>
    internal static IResult Problem(int statusCode, string code, string detail, int? triesLeft = null)
        => Results.Problem(detail: detail, statusCode: statusCode, extensions: Extensions(code, triesLeft));

    /// <summary>A failure of one request field, with <paramref name="code"/> also listed under that field in <c>errors</c>.</summary>
    /// <param name="statusCode">The response status.</param>
    /// <param name="code">The failure's code.</param>
    /// <param name="field">The request field, as the client names it in JSON.</param>
    /// <param name="detail">The English text.</param>
    /// <param name="triesLeft">The wrong sign-in tries its name has left, or null when the failure does not count them.</param>
    internal static IResult FieldProblem(int statusCode, string code, string field, string detail, int? triesLeft = null)
        => Results.ValidationProblem(
            FieldErrors(field, code), detail: detail, statusCode: statusCode, extensions: Extensions(code, triesLeft));

    /// <summary>The 503 a client retries after <paramref name="retryAfterSeconds"/>.</summary>
    /// <param name="retryAfterSeconds">The wait the response asks for.</param>
    internal static IResult ServiceUnavailable(int retryAfterSeconds)
        => RetryAfter(
            retryAfterSeconds,
            Problem(StatusCodes.Status503ServiceUnavailable, ErrorCodes.ServiceUnavailable, ProblemMessages.ServiceUnavailable));

    /// <summary><paramref name="problem"/> with a <c>Retry-After</c> header.</summary>
    /// <param name="seconds">The wait the header asks for.</param>
    /// <param name="problem">The response.</param>
    internal static IResult RetryAfter(int seconds, IResult problem) => new RetryAfterResult(seconds, problem);

    /// <summary>A 400 for one request field, with <paramref name="code"/> also listed under that field in <c>errors</c>.</summary>
    /// <param name="code">The failure's code.</param>
    /// <param name="field">The request field, as the client names it.</param>
    /// <param name="detail">The English text.</param>
    internal static ValidationProblem InvalidField(string code, string field, string detail)
        => TypedResults.ValidationProblem(FieldErrors(field, code), detail: detail, extensions: Extensions(code));

    private static Dictionary<string, string[]> FieldErrors(string field, string code) => new() { [field] = [code] };

    private static Dictionary<string, object?> Extensions(string code, int? triesLeft = null)
    {
        var extensions = new Dictionary<string, object?> { [CodeExtension] = code };
        if (triesLeft is { } count)
            extensions[TriesLeftExtension] = count;
        return extensions;
    }

    private sealed class RetryAfterResult(int seconds, IResult problem) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.RetryAfter = seconds.ToString(InvariantCulture);
            return problem.ExecuteAsync(httpContext);
        }
    }
}

internal static class ErrorCodes
{
    internal static IEnumerable<string> All()
        => typeof(ErrorCodes).GetFields(BindingFlags.Static | BindingFlags.Public)
            .Where(constant => constant.IsLiteral)
            .Select(constant => constant.GetRawConstantValue())
            .OfType<string>()
            .Order(StringComparer.Ordinal);

    public const string InvalidCredentials = "invalid_credentials";
    public const string AccountDisabled = "account_disabled";
    public const string RateLimited = "rate_limited";
    public const string RefreshTokenRequired = "refresh_token_required";
    public const string RefreshTokenInvalid = "refresh_token_invalid";
    public const string InvalidUsername = "invalid_username";
    public const string InvalidEmail = "invalid_email";
    public const string UsernameTaken = "username_taken";
    public const string EmailTaken = "email_taken";
    public const string PasswordTooShort = "password_too_short";
    public const string PasswordTooLong = "password_too_long";
    public const string CredentialTooLong = "credential_too_long";
    public const string PasswordPwned = "password_pwned";
    public const string PasswordUnchanged = "password_unchanged";
    public const string InviteTokenInvalid = "invite_token_invalid";
    public const string KindNotQueueable = "kind_not_queueable";
    public const string PasswordChangeRequired = "password_change_required";
    public const string CannotModifySelf = "cannot_modify_self";
    public const string PathInvalid = "path_invalid";
    public const string PathAlreadyAssigned = "path_already_assigned";
    public const string PathOverlaps = "path_overlaps";
    public const string InvalidDate = "invalid_date";
    public const string InvalidLimit = "invalid_limit";
    public const string InvalidPage = "invalid_page";
    public const string InvalidPageSize = "invalid_page_size";
    public const string InvalidCursor = "invalid_cursor";
    public const string PendingOrOutcome = "pending_or_outcome";
    public const string OrphanIdsOrAll = "orphan_ids_or_all";
    public const string InvalidOrphanCount = "invalid_orphan_count";
    public const string UnknownOrphans = "unknown_orphans";
    public const string InvalidAssetCount = "invalid_asset_count";
    public const string InvalidLanguage = "invalid_language";
    public const string InvalidGlass = "invalid_glass";
    public const string InvalidScheduleInterval = "invalid_schedule_interval";
    public const string StorageConfigStopping = "storage_config_stopping";
    public const string UserWorkRunning = "user_work_running";
    public const string SignInCooldown = "sign_in_cooldown";
    public const string ServiceUnavailable = "service_unavailable";
    public const string RequestBodyTooLarge = "request_body_too_large";
    public const string CrossSiteRequest = "cross_site_request";
}
