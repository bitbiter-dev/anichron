using Microsoft.AspNetCore.RateLimiting;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using static System.Globalization.CultureInfo;

namespace Anichron.API.Infrastructure;

internal static class RateLimiting
{
    private const int ipv6PrefixBytes = 8;

    // RemoteIpAddress is populated by UseForwardedHeaders before this middleware runs.
    // Requests with no resolvable IP share a tight "unresolved" bucket to prevent IP-hiding abuse.
    internal static string PartitionKey(HttpContext httpContext)
        => httpContext.Connection.RemoteIpAddress is { } address ? KeyOf(address) : "unresolved";

    private static string KeyOf(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            return address.MapToIPv4().ToString();
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        bytes.AsSpan(ipv6PrefixBytes).Clear();
        return $"{new IPAddress(bytes)}/{ipv6PrefixBytes * 8}";
    }

    internal static Task RejectAsync(HttpContext httpContext, TimeSpan retryAfter)
    {
        httpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(InvariantCulture);
        return ApiProblems.Problem(
                StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited, ProblemMessages.TooManyRequests)
            .ExecuteAsync(httpContext);
    }
}

internal static class AuthRateLimitPolicies
{
    internal const string Sensitive = "auth-sensitive";
    internal const string Refresh = "auth-refresh";
}

internal static class MediaRateLimitPolicies
{
    internal const string Purges = "asset-purges";
}

/// <summary>A per-client sliding window whose rejection asks the client to wait one whole window.</summary>
/// <param name="permitLimit">The requests one client may make per window.</param>
/// <param name="window">The window.</param>
/// <param name="segmentsPerWindow">The segments the window slides by.</param>
internal sealed class SlidingWindowPolicy(int permitLimit, TimeSpan window, int segmentsPerWindow) : IRateLimiterPolicy<string>
{
    public Func<OnRejectedContext, CancellationToken, ValueTask> OnRejected
        => (context, _) => new ValueTask(RateLimiting.RejectAsync(context.HttpContext, window));

    public RateLimitPartition<string> GetPartition(HttpContext httpContext)
        => RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: RateLimiting.PartitionKey(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                SegmentsPerWindow = segmentsPerWindow,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            });
}
