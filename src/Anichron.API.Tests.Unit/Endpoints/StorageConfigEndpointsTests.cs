using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class StorageConfigEndpointsTests
{
    private static readonly Guid AdminId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid MiraId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ConfigId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid ItemId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Instant Start = Instant.FromUtc(2026, 1, 1, 0, 0);

    private readonly IUserRepository users = Substitute.For<IUserRepository>();
    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkItemReader items = Substitute.For<IWorkItemReader>();
    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly IStorageConfigStopper stopper = Substitute.For<IStorageConfigStopper>();
    private readonly IAdminStorageConfigService service = Substitute.For<IAdminStorageConfigService>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly IAdminResponseMapper mapper = Substitute.For<IAdminResponseMapper>();

    public StorageConfigEndpointsTests()
    {
        clock.GetCurrentInstant().Returns(Start);
        workers.CoverageAsync(Start, Arg.Any<CancellationToken>()).Returns(new WorkerCoverage(false, new HashSet<Guid>([MiraId])));
        items.RunningByConfigAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, Guid>());
    }

    private const string Stopping = "The storage config is stopping; try again once its running work has ended.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClaimsPrincipal Admin => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, AdminId.ToString())], "Test"));

    private static ClaimsPrincipal Nobody => new(new ClaimsIdentity());

    private StorageConfigRowReader Rows => new(configs, items, workers, clock);

    private static StorageConfigWithOwner Config(
        Guid? id = null, Guid? ownerId = null, string owner = "mira", bool isDisabled = false, bool isRemoving = false, int assets = 7)
        => new(id ?? ConfigId, $"/data/originals/{owner}", ownerId ?? MiraId, owner, isDisabled, isRemoving, assets);

    private static StorageConfigDto Row(
        bool served = true, bool isDisabled = false, bool isStopping = false, Guid? stoppingItemId = null)
        => new(ConfigId, "/data/originals/mira", MiraId, "mira", served, isDisabled, isStopping, 7, stoppingItemId);

    private void Running(Guid configId, Guid itemId)
        => items.RunningByConfigAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(configId)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, Guid> { [configId] = itemId });

    private void Holds(StorageConfigWithOwner? config)
        => configs.FindWithOwnerAsync(ConfigId, Arg.Any<CancellationToken>()).Returns(config);

    // ==========================================================================
    // ListAsync
    // ==========================================================================

    [Fact]
    public async Task ListAsync_EveryConfig_IsARowWithItsCoverageStateCountAndTheItemAStopWaitsForAsync()
    {
        var alice = Guid.NewGuid();
        var (enabledRunning, disabledRunning, removing, disabled) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        configs.ListWithOwnersAsync(null, Ct).Returns([
            Config(ConfigId, alice, "alice", assets: 1),
            Config(enabledRunning, assets: 2),
            Config(disabledRunning, isDisabled: true, assets: 3),
            Config(removing, isDisabled: true, isRemoving: true, assets: 4),
            Config(disabled, isDisabled: true, assets: 5),
        ]);
        var (crawl, burst) = (Guid.NewGuid(), Guid.NewGuid());
        items.RunningByConfigAsync(
                Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { ConfigId, enabledRunning, disabledRunning, removing, disabled })),
                Ct)
            .Returns(new Dictionary<Guid, Guid> { [enabledRunning] = crawl, [disabledRunning] = burst });

        var result = await StorageConfigEndpoints.ListAsync(null, users, Rows, Ct);

        result.Should().BeOfType<Ok<List<StorageConfigDto>>>().Which.Value.Should().Equal(
            new StorageConfigDto(ConfigId, "/data/originals/alice", alice, "alice", false, false, false, 1, null),
            new StorageConfigDto(enabledRunning, "/data/originals/mira", MiraId, "mira", true, false, false, 2, null),
            new StorageConfigDto(disabledRunning, "/data/originals/mira", MiraId, "mira", true, true, true, 3, burst),
            new StorageConfigDto(removing, "/data/originals/mira", MiraId, "mira", true, true, true, 4, null),
            new StorageConfigDto(disabled, "/data/originals/mira", MiraId, "mira", true, true, false, 5, null));
        await users.DidNotReceive().FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_KnownUser_ListsOnlyThatUsersConfigsAsync()
    {
        users.FindByIdAsync(MiraId, Ct).Returns(new User { Id = MiraId });
        configs.ListWithOwnersAsync(MiraId, Ct).Returns([Config()]);

        var result = await StorageConfigEndpoints.ListAsync(MiraId, users, Rows, Ct);

        result.Should().BeOfType<Ok<List<StorageConfigDto>>>().Which.Value.Should().Equal(Row());
    }

    [Fact]
    public async Task ListAsync_UnknownUser_IsNotFoundWithoutReadingConfigsAsync()
    {
        users.FindByIdAsync(MiraId, Ct).Returns((User?)null);

        var result = await StorageConfigEndpoints.ListAsync(MiraId, users, Rows, Ct);

        result.Should().BeOfType<NotFound>();
        await configs.DidNotReceive().ListWithOwnersAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // AddAsync
    // ==========================================================================

    private static AddStorageConfigRequest Request => new(MiraId, "/data/originals/mira");

    [Fact]
    public async Task AddAsync_CallerWithoutAnId_IsUnauthorizedAsync()
    {
        var result = await StorageConfigEndpoints.AddAsync(Request, Nobody, service, mapper, Rows, Ct);

        result.Should().BeOfType<UnauthorizedHttpResult>();
        service.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task AddAsync_Added_Is201WithTheRowAndItsLocationAsync()
    {
        service.AddAsync(MiraId, "/data/originals/mira", AdminId, Ct)
            .Returns(new UserStorageConfig { Id = ConfigId, UserId = MiraId, RootPath = "/data/originals/mira" });
        Holds(Config());

        var result = await StorageConfigEndpoints.AddAsync(Request, Admin, service, mapper, Rows, Ct);

        var created = result.Should().BeOfType<Created<StorageConfigDto>>().Which;
        created.Location.Should().Be($"/api/v1/admin/storage-configs/{ConfigId}");
        created.Value.Should().Be(Row());
    }

    [Fact]
    public async Task AddAsync_Rejected_IsTheMappersProblemAsync()
    {
        var problem = Microsoft.AspNetCore.Http.TypedResults.Conflict();
        service.AddAsync(MiraId, "/data/originals/mira", AdminId, Ct)
            .Returns(ServiceResult.Fail<UserStorageConfig, IAddStorageConfigError>(new PathOverlaps()));
        mapper.GetAddStorageConfigProblem(new PathOverlaps()).Returns(problem);

        var result = await StorageConfigEndpoints.AddAsync(Request, Admin, service, mapper, Rows, Ct);

        result.Should().BeSameAs(problem);
    }

    // ==========================================================================
    // DisableAsync
    // ==========================================================================

    [Theory]
    [InlineData(StopOutcome.Disabled)]
    [InlineData(StopOutcome.Stopping)]
    public async Task DisableAsync_Stopped_Is200WithTheRowAsync(StopOutcome outcome)
    {
        stopper.StopAsync(ConfigId, StopAction.Disable, Ct).Returns(outcome);
        Holds(Config(isDisabled: true));
        Running(ConfigId, ItemId);

        var result = await StorageConfigEndpoints.DisableAsync(ConfigId, stopper, Rows, Ct);

        result.Should().BeOfType<Ok<StorageConfigDto>>()
            .Which.Value.Should().Be(Row(isDisabled: true, isStopping: true, stoppingItemId: ItemId));
    }

    [Fact]
    public async Task DisableAsync_UnknownConfig_IsNotFoundAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Disable, Ct).Returns(StopOutcome.NotFound);

        (await StorageConfigEndpoints.DisableAsync(ConfigId, stopper, Rows, Ct)).Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task DisableAsync_Stopping_Is409StorageConfigStoppingAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Disable, Ct).Returns(StopOutcome.Refused);

        var result = await StorageConfigEndpoints.DisableAsync(ConfigId, stopper, Rows, Ct);

        ProblemAssertions.AssertProblem(result, 409, "storage_config_stopping", Stopping);
    }

    [Fact]
    public async Task DisableAsync_ConfigGoneBeforeItIsRead_IsNotFoundAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Disable, Ct).Returns(StopOutcome.Disabled);
        Holds(null);

        (await StorageConfigEndpoints.DisableAsync(ConfigId, stopper, Rows, Ct)).Should().BeOfType<NotFound>();
    }

    // ==========================================================================
    // EnableAsync
    // ==========================================================================

    [Fact]
    public async Task EnableAsync_CallerWithoutAnId_IsUnauthorizedAsync()
    {
        var result = await StorageConfigEndpoints.EnableAsync(ConfigId, Nobody, stopper, queue, Rows, Ct);

        result.Should().BeOfType<UnauthorizedHttpResult>();
        stopper.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task EnableAsync_Enabled_Is200WithTheRowAfterQueueingACrawlAsync()
    {
        stopper.EnableAsync(ConfigId, Ct).Returns(EnableOutcome.Enabled);
        Holds(Config());

        var result = await StorageConfigEndpoints.EnableAsync(ConfigId, Admin, stopper, queue, Rows, Ct);

        result.Should().BeOfType<Ok<StorageConfigDto>>().Which.Value.Should().Be(Row());
        Received.InOrder(() =>
        {
            _ = stopper.EnableAsync(ConfigId, Ct);
            _ = queue.EnqueueAsync(new CrawlPayload(ConfigId), AdminId, Ct);
        });
    }

    [Fact]
    public async Task EnableAsync_AlreadyEnabled_Is200WithTheRowAndQueuesNothingAsync()
    {
        stopper.EnableAsync(ConfigId, Ct).Returns(EnableOutcome.AlreadyEnabled);
        Holds(Config());

        var result = await StorageConfigEndpoints.EnableAsync(ConfigId, Admin, stopper, queue, Rows, Ct);

        result.Should().BeOfType<Ok<StorageConfigDto>>().Which.Value.Should().Be(Row());
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task EnableAsync_UnknownConfig_IsNotFoundAndQueuesNothingAsync()
    {
        stopper.EnableAsync(ConfigId, Ct).Returns(EnableOutcome.NotFound);

        (await StorageConfigEndpoints.EnableAsync(ConfigId, Admin, stopper, queue, Rows, Ct)).Should().BeOfType<NotFound>();
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task EnableAsync_Stopping_Is409StorageConfigStoppingAndQueuesNothingAsync()
    {
        stopper.EnableAsync(ConfigId, Ct).Returns(EnableOutcome.Refused);

        var result = await StorageConfigEndpoints.EnableAsync(ConfigId, Admin, stopper, queue, Rows, Ct);

        ProblemAssertions.AssertProblem(result, 409, "storage_config_stopping", Stopping);
        queue.ReceivedCalls().Should().BeEmpty();
    }

    // ==========================================================================
    // RemoveAsync
    // ==========================================================================

    [Fact]
    public async Task RemoveAsync_Removed_Is204Async()
    {
        stopper.StopAsync(ConfigId, StopAction.Remove, Ct).Returns(StopOutcome.Removed);

        (await StorageConfigEndpoints.RemoveAsync(ConfigId, stopper, Rows, Ct)).Should().BeOfType<NoContent>();
    }

    [Fact]
    public async Task RemoveAsync_Stopping_Is202WithTheStoppingRowAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Remove, Ct).Returns(StopOutcome.Stopping);
        Holds(Config(isDisabled: true, isRemoving: true));

        var result = await StorageConfigEndpoints.RemoveAsync(ConfigId, stopper, Rows, Ct);

        var accepted = result.Should().BeOfType<Accepted<StorageConfigDto>>().Which;
        accepted.Location.Should().BeNull();
        accepted.Value.Should().Be(Row(isDisabled: true, isStopping: true));
    }

    [Fact]
    public async Task RemoveAsync_StoppingConfigDeletedBeforeItIsRead_Is204Async()
    {
        stopper.StopAsync(ConfigId, StopAction.Remove, Ct).Returns(StopOutcome.Stopping);
        Holds(null);

        (await StorageConfigEndpoints.RemoveAsync(ConfigId, stopper, Rows, Ct)).Should().BeOfType<NoContent>();
    }

    [Fact]
    public async Task RemoveAsync_UnknownConfig_IsNotFoundAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Remove, Ct).Returns(StopOutcome.NotFound);

        (await StorageConfigEndpoints.RemoveAsync(ConfigId, stopper, Rows, Ct)).Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task RemoveAsync_DisableStopping_Is409StorageConfigStoppingAsync()
    {
        stopper.StopAsync(ConfigId, StopAction.Remove, Ct).Returns(StopOutcome.Refused);

        var result = await StorageConfigEndpoints.RemoveAsync(ConfigId, stopper, Rows, Ct);

        ProblemAssertions.AssertProblem(result, 409, "storage_config_stopping", Stopping);
    }
}
