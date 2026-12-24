using Anichron.API.Settings;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace Anichron.API.Infrastructure;

/// <summary>
/// Answers a request that failed on a transient database error, such as an unreachable database or a deadlock, with a
/// 503 the client can retry, and leaves every other exception to the server error.
/// </summary>
/// <param name="logger">Notes each request answered with the 503, and its cause.</param>
internal sealed partial class DatabaseUnavailableHandler(ILogger<DatabaseUnavailableHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (Transient(exception) is not { } cause)
            return false;

        var (method, path) = (httpContext.Request.Method, httpContext.Request.Path);
        if (cause is PostgresException failed)
            Log.DatabaseFailed(logger, method, path, failed.SqlState, failed.MessageText);
        else
            Log.DatabaseUnreachable(logger, method, path, cause.Message);
        await ApiProblems.ServiceUnavailable(AppDefaults.Database.RetryAfterSeconds).ExecuteAsync(httpContext);
        return true;
    }

    private static NpgsqlException? Transient(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException { IsTransient: true } transient)
                return transient;
        }

        return null;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "{Method} {Path} answered 503: the database is unreachable ({Reason}).")]
        public static partial void DatabaseUnreachable(ILogger logger, string method, string path, string reason);

        [LoggerMessage(Level = LogLevel.Warning, Message = "{Method} {Path} answered 503: the database answered {SqlState} ({Reason}).")]
        public static partial void DatabaseFailed(ILogger logger, string method, string path, string sqlState, string reason);
    }
}
