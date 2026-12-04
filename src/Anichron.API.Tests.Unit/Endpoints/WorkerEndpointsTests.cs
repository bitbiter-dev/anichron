using Anichron.API.Endpoints;
using Anichron.Core.Work;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class WorkerEndpointsTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 4, 9, 0);

    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListAsync_ReturnsTheWorkersRunningAtTheCurrentInstantAsync()
    {
        clock.GetCurrentInstant().Returns(Now);
        workers.ListAsync(Now, Ct).Returns([
            new WorkerView("*@host", true, Now - Duration.FromHours(1), Now, null),
            new WorkerView("mira@host", false, Now - Duration.FromDays(1), Now - Duration.FromHours(2), "mira"),
        ]);

        var result = await WorkerEndpoints.ListAsync(workers, clock, Ct);

        result.Value.Should().Equal(
            new WorkerDto("*@host", true, Now - Duration.FromHours(1), Now, null),
            new WorkerDto("mira@host", false, Now - Duration.FromDays(1), Now - Duration.FromHours(2), "mira"));
    }
}
