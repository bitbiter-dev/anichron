using Anichron.API.Endpoints;
using Anichron.API.Infrastructure;
using Anichron.API.Settings;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class WorkItemEndpointsTests
{
    private static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);
    private static readonly Guid ItemId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ConfigId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid AdminId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    private readonly IWorkItemReader reader = Substitute.For<IWorkItemReader>();
    private readonly IWorkItemCanceller canceller = Substitute.For<IWorkItemCanceller>();
    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => Start + Duration.FromSeconds(seconds);

    private static WorkItemView View(
        WorkItemStatus status,
        string? result = /*lang=json,strict*/ """{"found": 8, "processed": 7, "failed": 1}""",
        string? error = "IOException: the root is gone")
        => new(ItemId, WorkKind.Crawl, ConfigId, AdminId, "alice", "mira", At(1), status, 2, 1, "all@host",
            At(2), At(9), At(9), new WorkProgress(7, 8), result, error, null);

    private static readonly KeysetCursor Last = new(At(1), ItemId);

    private void Pages(KeysetCursor? next = null, Instant? latest = null)
    {
        reader.LatestUpdateAsync(Arg.Any<CancellationToken>()).Returns(latest ?? At(30));
        reader.ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>())
              .Returns(new KeysetPage<WorkItemView>([View(WorkItemStatus.Running)], next));
    }

    // ==========================================================================
    // ListAsync
    // ==========================================================================

    [Fact]
    public async Task ListAsync_NoPaging_ReadsTheFirstPageOfTwentyAsync()
    {
        Pages();

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Finished, null, null, reader, Ct);

        var page = result.Result.Should().BeOfType<Ok<WorkItemPageDto>>().Which.Value!;
        page.Items.Should().ContainSingle().Which.Id.Should().Be(ItemId);
        page.Next.Should().BeNull();
        await reader.Received(1).ListAsync(
            new WorkItemQuery(WorkItemGroup.Finished, After: null, Size: 20), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_MorePages_NextIsTheLastItemsCursorAsync()
    {
        Pages(next: Last);

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, null, null, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemPageDto>>().Which.Value!.Next.Should().Be(KeysetCursors.Format(Last));
    }

    [Fact]
    public async Task ListAsync_After_ReadsThePageAfterThatCursorAsync()
    {
        Pages();

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, KeysetCursors.Format(Last), 5, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemPageDto>>();
        await reader.Received(1).ListAsync(new WorkItemQuery(WorkItemGroup.Active, Last, Size: 5), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("not a cursor")]
    [InlineData("bm90IGEgY3Vyc29y")]
    public async Task ListAsync_UnreadableAfter_IsAValidationProblemAsync(string after)
    {
        Pages();

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, after, null, reader, Ct);

        ProblemAssertions.AssertInvalidField(
            result.Result, "after", "invalid_cursor", "after must be the next cursor of an earlier page.");
        await reader.DidNotReceive().ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_CarriesTheStreamPointReadBeforeThePageAsync()
    {
        Pages(latest: At(30));

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, null, null, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemPageDto>>().Which.Value!.StreamFrom.Should().Be("2026-10-18T09:00:30Z");
        Received.InOrder(() =>
        {
            _ = reader.LatestUpdateAsync(Arg.Any<CancellationToken>());
            _ = reader.ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ListAsync_NoItemsYet_StreamsFromTheBeginningAsync()
    {
        reader.LatestUpdateAsync(Arg.Any<CancellationToken>()).Returns((Instant?)null);
        reader.ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>()).Returns(new KeysetPage<WorkItemView>([], null));

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, null, null, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemPageDto>>().Which.Value!.StreamFrom.Should().Be("1970-01-01T00:00:00Z");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public async Task ListAsync_PageSizeInRange_IsReadAsync(int pageSize)
    {
        Pages();

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, null, pageSize, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemPageDto>>();
        await reader.Received(1).ListAsync(new WorkItemQuery(WorkItemGroup.Active, null, pageSize), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CountsAsync_ReturnsEachGroupsCountAsync()
    {
        reader.CountsAsync(Arg.Any<CancellationToken>()).Returns(new WorkItemCounts(Active: 3, Finished: 15));

        var result = await WorkItemEndpoints.CountsAsync(reader, Ct);

        result.Value.Should().Be(new WorkItemCountsDto(Active: 3, Finished: 15));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task ListAsync_PageSizeOutOfRange_IsAValidationProblemAsync(int pageSize)
    {
        Pages();

        var result = await WorkItemEndpoints.ListAsync(WorkItemGroup.Active, null, pageSize, reader, Ct);

        ProblemAssertions.AssertInvalidField(result.Result, "pageSize", "invalid_page_size", "pageSize must be from 1 to 200.");
        await reader.DidNotReceive().ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // GetAsync
    // ==========================================================================

    [Fact]
    public async Task GetAsync_KnownId_ReturnsTheItemAsync()
    {
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(View(WorkItemStatus.Running));

        var result = await WorkItemEndpoints.GetAsync(ItemId, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemDto>>().Which.Value!.Id.Should().Be(ItemId);
    }

    [Fact]
    public async Task GetAsync_UnknownId_IsNotFoundAsync()
    {
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns((WorkItemView?)null);

        var result = await WorkItemEndpoints.GetAsync(ItemId, reader, Ct);

        result.Result.Should().BeOfType<NotFound>();
    }

    // ==========================================================================
    // StreamEvents
    // ==========================================================================

    // ==========================================================================
    // QueueWorkAsync
    // ==========================================================================

    private static ClaimsPrincipal Admin => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, AdminId.ToString())], "Test"));

    private static UserStorageConfig ActiveConfig()
        => new() { Id = ConfigId, UserId = AdminId, RootPath = "/data/originals/alice", IsActive = true };

    private Task<Results<Created<WorkItemDto>, Ok<WorkItemDto>, ValidationProblem, NotFound, UnauthorizedHttpResult>> QueueAsync(
        WorkKind kind = WorkKind.Crawl, ClaimsPrincipal? caller = null)
        => WorkItemEndpoints.QueueWorkAsync(
            new QueueWorkRequest(kind, ConfigId), caller ?? Admin, configs, queue, reader, new QueueableWork(), Ct);

    [Fact]
    public async Task QueueWorkAsync_CallerWithoutAnId_IsUnauthorizedAsync()
    {
        configs.FindByIdAsync(ConfigId, Ct).Returns(ActiveConfig());

        var result = await QueueAsync(caller: new ClaimsPrincipal(new ClaimsIdentity()));

        result.Result.Should().BeOfType<UnauthorizedHttpResult>();
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task QueueWorkAsync_KindNotQueueable_ReturnsBadRequestAsync()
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
        reader.FindAsync(ItemId, Ct).Returns(View(WorkItemStatus.Queued));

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
        reader.FindAsync(ItemId, Ct).Returns(View(WorkItemStatus.Queued));

        var result = await QueueAsync(WorkKind.Crawl);

        var ok = result.Result.Should().BeOfType<Ok<WorkItemDto>>().Subject;
        ok.Value!.Id.Should().Be(ItemId);
    }

    // ==========================================================================
    // CancelAsync
    // ==========================================================================

    private void Cancels(CancelOutcome outcome, WorkItemStatus statusAfter)
    {
        canceller.CancelAsync(ItemId, Arg.Any<CancellationToken>()).Returns(outcome);
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(View(statusAfter));
    }

    [Fact]
    public async Task CancelAsync_QueuedItem_ReturnsTheCancelledItemAsync()
    {
        Cancels(CancelOutcome.Cancelled, WorkItemStatus.Cancelled);

        var result = await WorkItemEndpoints.CancelAsync(ItemId, canceller, reader, Ct);

        result.Result.Should().BeOfType<Ok<WorkItemDto>>().Which.Value!.Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task CancelAsync_RunningItem_IsAcceptedWithTheItemAndItsLocationAsync()
    {
        Cancels(CancelOutcome.Requested, WorkItemStatus.Running);

        var result = await WorkItemEndpoints.CancelAsync(ItemId, canceller, reader, Ct);

        var accepted = result.Result.Should().BeOfType<Accepted<WorkItemDto>>().Which;
        accepted.Location.Should().Be("/api/v1/admin/work-items/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        accepted.Value!.Status.Should().Be("Running");
    }

    [Fact]
    public async Task CancelAsync_FinishedItem_IsAConflictShowingTheItemAsync()
    {
        Cancels(CancelOutcome.Finished, WorkItemStatus.Succeeded);

        var result = await WorkItemEndpoints.CancelAsync(ItemId, canceller, reader, Ct);

        result.Result.Should().BeOfType<Conflict<WorkItemDto>>().Which.Value!.Status.Should().Be("Succeeded");
    }

    [Fact]
    public async Task CancelAsync_UnknownId_IsNotFoundWithoutReadingAsync()
    {
        canceller.CancelAsync(ItemId, Arg.Any<CancellationToken>()).Returns(CancelOutcome.NotFound);

        var result = await WorkItemEndpoints.CancelAsync(ItemId, canceller, reader, Ct);

        result.Result.Should().BeOfType<NotFound>();
        await reader.DidNotReceive().FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(CancelOutcome.Cancelled)]
    [InlineData(CancelOutcome.Requested)]
    [InlineData(CancelOutcome.Finished)]
    public async Task CancelAsync_ItemDeletedBeforeItIsRead_IsNotFoundAsync(CancelOutcome outcome)
    {
        canceller.CancelAsync(ItemId, Arg.Any<CancellationToken>()).Returns(outcome);
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns((WorkItemView?)null);

        var result = await WorkItemEndpoints.CancelAsync(ItemId, canceller, reader, Ct);

        result.Result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public void StreamEvents_AnswersWithAServerSentEventStream()
    {
        var events = new WorkItemEvents(reader, TimeProvider.System, Options.Create(new WorkItemEventsSettings()));

        WorkItemEndpoints.StreamEvents(null, events, Ct).Should().BeOfType<ServerSentEventsResult<WorkItemDto>>();
    }

    // ==========================================================================
    // WorkItemDtoMapper
    // ==========================================================================

    [Fact]
    public void ToDto_ShowsTheItemWithIsoTimesAndNamedEnums()
    {
        var dto = WorkItemDtoMapper.ToDto(View(WorkItemStatus.Running) with { FinishedAt = null });

        dto.Should().BeEquivalentTo(new
        {
            Id = ItemId,
            Kind = "Crawl",
            StorageConfigId = ConfigId,
            RequestedBy = AdminId,
            RequestedByName = "alice",
            OwnerName = "mira",
            Status = "Running",
            Attempt = 2,
            Stalls = 1,
            ClaimedBy = "all@host",
            RequestedAt = At(1),
            StartedAt = At(2),
            FinishedAt = (Instant?)null,
            UpdatedAt = At(9),
            Progress = new WorkProgressDto(7, 8),
        });
    }

    [Fact]
    public void ToDto_NotStarted_HasNoStartTime()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Queued) with { StartedAt = null }).StartedAt.Should().BeNull();

    [Fact]
    public void ToDto_Finished_HasItsFinishTime()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Succeeded)).FinishedAt.Should().Be(At(9));

    [Fact]
    public void ToDto_Succeeded_ShowsTheKindsResultAndNoError()
    {
        var dto = WorkItemDtoMapper.ToDto(View(WorkItemStatus.Succeeded));

        dto.Result.Should().Be(new CrawlResult(8, 7, 1));
        dto.Error.Should().BeNull();
    }

    [Fact]
    public void ToDto_SucceededWithoutAResult_ShowsNoResult()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Succeeded, result: null)).Result.Should().BeNull();

    [Fact]
    public void ToDto_Succeeded_ResultIsNotPartial()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Succeeded)).ResultIsPartial.Should().BeFalse();

    [Fact]
    public void ToDto_Failed_ShowsTheErrorAndProgressButNoResult()
    {
        var dto = WorkItemDtoMapper.ToDto(View(WorkItemStatus.Failed));

        dto.Error.Should().Be("IOException: the root is gone");
        dto.Progress.Should().Be(new WorkProgressDto(7, 8));
        dto.Result.Should().BeNull();
        dto.ResultIsPartial.Should().BeFalse();
    }

    [Fact]
    public void ToDto_Cancelled_ShowsTheResultAndProgressMarkedPartial()
    {
        var dto = WorkItemDtoMapper.ToDto(View(WorkItemStatus.Cancelled, error: null));

        dto.Result.Should().Be(new CrawlResult(8, 7, 1));
        dto.Progress.Should().Be(new WorkProgressDto(7, 8));
        dto.ResultIsPartial.Should().BeTrue();
        dto.Error.Should().BeNull();
    }

    [Fact]
    public void ToDto_CancelledAsSuperseded_ShowsTheError()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Cancelled, result: null)).Error
            .Should().Be("IOException: the root is gone");

    [Fact]
    public void ToDto_CancelRequested_ShowsWhen()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Running) with { CancelRequestedAt = At(4) }).CancelRequestedAt
            .Should().Be(At(4));

    [Fact]
    public void ToDto_NoCancelRequested_ShowsNone()
        => WorkItemDtoMapper.ToDto(View(WorkItemStatus.Running)).CancelRequestedAt.Should().BeNull();

    [Theory]
    [InlineData(WorkItemStatus.Queued)]
    [InlineData(WorkItemStatus.Running)]
    public void ToDto_NotFinished_ShowsNeitherResultNorError(WorkItemStatus status)
    {
        var dto = WorkItemDtoMapper.ToDto(View(status));

        dto.Result.Should().BeNull();
        dto.Error.Should().BeNull();
        dto.ResultIsPartial.Should().BeFalse();
    }
}
