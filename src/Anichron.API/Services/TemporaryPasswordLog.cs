namespace Anichron.API.Services;

internal static partial class TemporaryPasswordLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Temporary password for admin '{Username}': {TemporaryPassword} (it must be changed at first sign-in; pass ADMIN_RESET=true only to a one-shot `docker compose run --rm anichron-migrate`)")]
    public static partial void Issued(ILogger logger, string username, string temporaryPassword);
}
