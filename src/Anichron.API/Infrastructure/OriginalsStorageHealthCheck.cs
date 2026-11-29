using Anichron.Infrastructure.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Anichron.API.Infrastructure;

// Mirrors ProxyStorageHealthCheck for the originals mount. Both exist because the two stores
// fail independently: proxies are local SSD, originals are the user's storage.
//
// ⚠️ Degraded, not Unhealthy, when the directory is missing. A vanished originals mount stops
// on-demand serving of originals, but proxies and every other endpoint keep working — so
// reporting Unhealthy would pull the whole API out of rotation for a partial loss of function.
// A THROWING store is a different condition (unreadable or hung mount rather than absent)
// and does report Unhealthy, carrying the exception for diagnosis.
internal sealed class OriginalsStorageHealthCheck(IOriginalStore store) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return Task.FromResult(
                store.RootExists()
                    ? HealthCheckResult.Healthy("Originals storage directory found.")
                    : HealthCheckResult.Degraded("Originals storage directory not found."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Originals storage check failed.", ex));
        }
    }
}
