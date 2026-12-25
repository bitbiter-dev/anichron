namespace Anichron.API.Infrastructure;

internal static class ProblemMessages
{
    internal const string UsernameTaken = "Username is already taken.";
    internal const string EmailTaken = "An account with this email already exists.";
    internal const string InvalidEmail = "The provided email address is not valid.";
    internal const string PasswordPwned = "This password has appeared in a known data breach. Please choose a different one.";
    internal const string PasswordUnchanged = "The new password must differ from the current one.";
    private const string invalidCredentials = "The username, email, or password is incorrect.";
    internal const string AccountDisabled = "This account has been disabled. Please contact an administrator.";
    internal const string MustChangePassword = "Password change required before continuing.";

    internal static string InvalidCredentials(int? triesLeft)
        => triesLeft is { } count ? $"{invalidCredentials} {Tries(count)} left before a wait." : invalidCredentials;

    private static string Tries(int count) => $"{count} tr{(count == 1 ? "y" : "ies")}";
    internal static string SignInCooldown(int secondsRemaining) => $"Too many wrong sign-ins with this name. Please try again in {secondsRemaining} second{(secondsRemaining == 1 ? string.Empty : "s")}.";
    internal const string RefreshTokenRequired = "Refresh token is required.";
    internal const string RefreshTokenInvalid = "Refresh token is invalid or has expired.";
    internal const string TooManyRequests = "Too many requests. Please try again later.";
    internal const string ServiceUnavailable = "The service is temporarily unavailable. Try again shortly.";
    internal const string InviteTokenInvalid = "The invite token is invalid, expired, or has already been used.";
    internal const string CannotModifySelf = "You cannot modify your own account.";
    internal const string PathAlreadyAssigned = "This root path is already assigned to a storage config.";
    internal const string PathInvalid = $"The root path must be an absolute path to a folder inside {StoragePath.OriginalsRoot}.";
    internal const string PathOverlaps = "The root path contains, or is contained by, an existing storage config.";
    internal const string StorageConfigStopping = "The storage config is stopping; try again once its running work has ended.";
    internal const string RequestBodyTooLarge = "The request body is larger than the API takes.";
    internal const string CrossSiteRequest = "The API takes no request from another site's page.";
    internal const string UserWorkRunning = "The user's storage configs still have running work; try again once it has ended.";
}
