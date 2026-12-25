using Anichron.API.Endpoints.Admin;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Tests.Unit.Endpoints.Admin;

public sealed class WorkerEndpointsTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 4, 9, 0);
    private static readonly Guid Item = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListAsync_ReturnsTheWorkersRunningAtTheCurrentInstantAsync()
    {
        clock.GetCurrentInstant().Returns(Now);
        workers.ListAsync(Now, Ct).Returns([
            new WorkerView("*@host", true, Now, null, new WorkerItem(Item, WorkKind.Crawl, "mira"), null, 3_000_000_000),
            new WorkerView("mira@host", false, Now - Duration.FromHours(2), "mira", null, null, null),
            new WorkerView("alice@host", false, Now, "alice", null, new WorkerAbandoned(WorkKind.CompactPreview, "alice"), null),
        ]);

        var result = await WorkerEndpoints.ListAsync(workers, clock, Ct);

        result.Value.Should().Equal(
            new WorkerDto("*@host", true, Now, null, new WorkerItemDto(Item, "Crawl", "mira"), null, 3_000_000_000),
            new WorkerDto("mira@host", false, Now - Duration.FromHours(2), "mira", null, null, null),
            new WorkerDto("alice@host", false, Now, "alice", null, new WorkerAbandonedDto("CompactPreview", "alice"), null));
    }
}
