using Anichron.API.Infrastructure;
using Anichron.Core.Work;
using Anichron.Infrastructure.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ProxyStorageHealthCheckTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 4, 9, 0);

    private readonly IProxyStore store = Substitute.For<IProxyStore>();
    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    public ProxyStorageHealthCheckTests() => clock.GetCurrentInstant().Returns(Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<HealthCheckResult> CheckAsync() => new ProxyStorageHealthCheck(store, workers, clock).CheckHealthAsync(BuildContext(), Ct);

    private static HealthCheckContext BuildContext() => new()
    {
        Registration = new HealthCheckRegistration("proxyStorage", _ => null!, default, default)
    };

    [Fact]
    public async Task CheckHealthAsync_RootExists_ReturnsHealthy()
    {
        store.RootExists().Returns(true);

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Healthy);
        result.Description.Should().Be("Proxy storage directory found.");
    }

    [Fact]
    public async Task CheckHealthAsync_RootMissing_ReturnsDegraded()
    {
        store.RootExists().Returns(false);

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("Proxy storage directory not found.");
        await workers.DidNotReceive().IsProxyDiskShortAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_ARunningWorkerIsShortOfSpace_ReturnsDegraded()
    {
        store.RootExists().Returns(true);
        workers.IsProxyDiskShortAsync(Now, Ct).Returns(true);

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("Proxy disk short of space.");
    }

    [Fact]
    public async Task CheckHealthAsync_TheWorkersCannotBeRead_ReturnsUnhealthy()
    {
        store.RootExists().Returns(true);
        workers.IsProxyDiskShortAsync(Now, Ct).Returns<bool>(_ => throw new TimeoutException("database unreachable"));

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Unhealthy);
        result.Exception.Should().BeOfType<TimeoutException>();
        result.Description.Should().Be("Proxy storage check failed.");
    }

    [Fact]
    public async Task CheckHealthAsync_StoreThrows_ReturnsUnhealthy()
    {
        store.RootExists().Returns(_ => throw new IOException("mount unreachable"));

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Unhealthy);
        result.Exception.Should().BeOfType<IOException>();
        result.Description.Should().Be("Proxy storage check failed.");
    }
}
