using Anichron.Core.Work;
using Anichron.Infrastructure.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Anichron.API.Infrastructure;

internal sealed class ProxyStorageHealthCheck(IProxyStore store, IWorkerPresenceReader workers, IClock clock) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!store.RootExists())
                return HealthCheckResult.Degraded("Proxy storage directory not found.");

            return await workers.IsProxyDiskShortAsync(clock.GetCurrentInstant(), cancellationToken)
                ? HealthCheckResult.Degraded("Proxy disk short of space.")
                : HealthCheckResult.Healthy("Proxy storage directory found.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Proxy storage check failed.", ex);
        }
    }
}
