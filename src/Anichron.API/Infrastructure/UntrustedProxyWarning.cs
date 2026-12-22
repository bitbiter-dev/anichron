using Microsoft.AspNetCore.HttpOverrides;

namespace Anichron.API.Infrastructure;

/// <summary>
/// Warns, once per process, about a request whose <c>X-Forwarded-For</c> the forwarded-headers middleware did not apply,
/// because its peer is not a trusted proxy.
/// </summary>
/// <param name="logger">Where the warning goes.</param>
internal sealed partial class UntrustedProxyWarning(ILogger<UntrustedProxyWarning> logger)
{
    private int warned;

    /// <summary>Checks a request after <c>UseForwardedHeaders</c>, which records an applied forward in <c>X-Original-For</c>.</summary>
    /// <param name="context">The request.</param>
    public void Observe(HttpContext context)
    {
        var headers = context.Request.Headers;
        if (!headers.ContainsKey(ForwardedHeadersDefaults.XForwardedForHeaderName)
            || headers.ContainsKey(ForwardedHeadersDefaults.XOriginalForHeaderName)
            || Interlocked.Exchange(ref warned, 1) == 1)
        {
            return;
        }

        var peer = context.Connection.RemoteIpAddress!;
        Log.UntrustedProxy(logger, (peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer).ToString());
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "A request from {Peer} carried X-Forwarded-For, but that address is not a trusted proxy: "
            + "every client behind it shares one rate-limit bucket, and gets no Strict-Transport-Security over HTTPS. "
            + "If it is your reverse proxy, add its address to FORWARDEDHEADERS__KNOWNPROXIES or FORWARDEDHEADERS__KNOWNNETWORKS "
            + "(docs/self-hosting.md, \"Reverse proxy\"). Logged once per process.")]
        public static partial void UntrustedProxy(ILogger logger, string peer);
    }
}
