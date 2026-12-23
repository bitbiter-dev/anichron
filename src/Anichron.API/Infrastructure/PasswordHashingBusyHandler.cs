using Anichron.API.Security;
using Anichron.API.Settings;
using Microsoft.AspNetCore.Diagnostics;
using static System.Globalization.CultureInfo;

namespace Anichron.API.Infrastructure;

/// <summary>Answers a request refused a password hash, because every permit and queue place is taken, with a 503 the client can retry.</summary>
/// <param name="logger">Notes each request answered with the 503.</param>
internal sealed partial class PasswordHashingBusyHandler(ILogger<PasswordHashingBusyHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not PasswordHashingBusyException)
            return false;

        Log.HashingBusy(logger, httpContext.Request.Method, httpContext.Request.Path);
        httpContext.Response.Headers.RetryAfter = AppDefaults.Argon2.BusyRetryAfterSeconds.ToString(InvariantCulture);
        await ApiProblems.Problem(StatusCodes.Status503ServiceUnavailable, ErrorCodes.ServiceUnavailable, ProblemMessages.ServiceUnavailable)
            .ExecuteAsync(httpContext);
        return true;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "{Method} {Path} answered 503: every password hashing permit is taken.")]
        public static partial void HashingBusy(ILogger logger, string method, string path);
    }
}
