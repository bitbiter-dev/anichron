using Anichron.API.Endpoints;
using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class QueueWorkEndpointsTests
{
    private static readonly Guid AdminId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ConfigId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid ItemId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Instant Start = Instant.FromUtc(2026, 1, 1, 0, 0);

    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly IWorkItemReader reader = Substitute.For<IWorkItemReader>();
    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClaimsPrincipal Admin => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, AdminId.ToString())], "Test"));

    private static UserStorageConfig ActiveConfig()
        => new() { Id = ConfigId, UserId = AdminId, RootPath = "/data/originals/alice", IsActive = true };

    private static WorkItemView ItemView(Guid id)
        => new(id, WorkKind.Crawl, ConfigId, AdminId, "alice", "alice", Start, WorkItemStatus.Queued,
            1, 0, null, null, null, Start, WorkProgress.None, null, null, null);

    private Task<Results<Created<WorkItemDto>, Ok<WorkItemDto>, ValidationProblem, NotFound, UnauthorizedHttpResult>> QueueAsync(
        WorkKind kind = WorkKind.Crawl, Guid? storageConfigId = null, ClaimsPrincipal? caller = null)
        => WorkItemEndpoints.QueueWorkAsync(
            new QueueWorkRequest(kind, storageConfigId ?? ConfigId),
            caller ?? Admin, configs, queue, reader, Ct);

    // ==========================================================================
    // QueueWorkAsync
    // ==========================================================================

    [Fact]
    public async Task QueueWorkAsync_CallerWithoutAnId_IsUnauthorizedAsync()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns(ActiveConfig());

        var result = await QueueAsync(caller: new ClaimsPrincipal(new ClaimsIdentity()));

        result.Result.Should().BeOfType<UnauthorizedHttpResult>();
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task QueueWorkAsync_NonRequestableKind_ReturnsBadRequestAsync()
    {
        var result = await QueueAsync(WorkKind.ProxySweep);

        ProblemAssertions.AssertInvalidField(result.Result, "kind", ErrorCodes.KindNotQueueable, "ProxySweep cannot be queued.");
    }

    [Fact]
    public async Task QueueWorkAsync_ConfigNotFound_ReturnsNotFoundAsync()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns((UserStorageConfig?)null);

        var result = await QueueAsync();

        result.Result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task QueueWorkAsync_InactiveConfig_ReturnsNotFoundAsync()
    {
        var inactive = ActiveConfig();
        inactive.IsActive = false;
        configs.FindByIdAsync(ConfigId, Ct).Returns(inactive);

        var result = await QueueAsync();

        result.Result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task QueueWorkAsync_NewItem_Returns201WithLocationAsync()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns(ActiveConfig());
        queue.EnqueueAsync(new CrawlPayload(ConfigId), AdminId, Ct).Returns(new Enqueued(ItemId, Created: true));
        reader.FindAsync(ItemId, Ct).Returns(ItemView(ItemId));

        var result = await QueueAsync(WorkKind.Crawl);

        var created = result.Result.Should().BeOfType<Created<WorkItemDto>>().Subject;
        created.Location.Should().Be($"/api/v1/admin/work-items/{ItemId}");
        created.Value!.Id.Should().Be(ItemId);
    }

    [Fact]
    public async Task QueueWorkAsync_ExistingItem_Returns200Async()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns(ActiveConfig());
        queue.EnqueueAsync(new CrawlPayload(ConfigId), AdminId, Ct).Returns(new Enqueued(ItemId, Created: false));
        reader.FindAsync(ItemId, Ct).Returns(ItemView(ItemId));

        var result = await QueueAsync(WorkKind.Crawl);

        var ok = result.Result.Should().BeOfType<Ok<WorkItemDto>>().Subject;
        ok.Value!.Id.Should().Be(ItemId);
    }

    [Fact]
    public async Task QueueWorkAsync_ItemDisappearsAfterEnqueue_ReturnsNotFoundAsync()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns(ActiveConfig());
        queue.EnqueueAsync(new CrawlPayload(ConfigId), AdminId, Ct).Returns(new Enqueued(ItemId, Created: true));
        reader.FindAsync(ItemId, Ct).Returns((WorkItemView?)null);

        var result = await QueueAsync(WorkKind.Crawl);

        result.Result.Should().BeOfType<NotFound>();
    }

    // ==========================================================================
    // ListActiveAsync
    // ==========================================================================

    private static readonly Guid MiraId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid MiraConfigId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    private Task<Ok<List<ActiveConfigWithOwnerDto>>> ListActiveAsync()
        => StorageConfigEndpoints.ListActiveAsync(configs, workers, clock, Ct);

    [Fact]
    public async Task ListActiveAsync_ReturnsActiveConfigsAsDtosMarkingThoseARunningWorkerServesAsync()
    {
        clock.GetCurrentInstant().Returns(Start);
        configs.ListActiveWithOwnersAsync(Ct).Returns([
            new(ConfigId, "/data/originals/alice", AdminId, "alice"),
            new(MiraConfigId, "/data/originals/mira", MiraId, "mira"),
        ]);
        workers.CoverageAsync(Start, Ct).Returns(new WorkerCoverage(false, new HashSet<Guid>([MiraId])));

        var result = await ListActiveAsync();

        result.Value.Should().Equal(
            new ActiveConfigWithOwnerDto(ConfigId, "/data/originals/alice", "alice", false),
            new ActiveConfigWithOwnerDto(MiraConfigId, "/data/originals/mira", "mira", true));
    }

    [Fact]
    public async Task ListActiveAsync_Empty_ReturnsEmptyListAsync()
    {
        configs.ListActiveWithOwnersAsync(Ct).Returns([]);
        workers.CoverageAsync(Arg.Any<Instant>(), Ct).Returns(new WorkerCoverage(false, new HashSet<Guid>()));

        var result = await ListActiveAsync();

        result.Value.Should().BeEmpty();
    }
}
