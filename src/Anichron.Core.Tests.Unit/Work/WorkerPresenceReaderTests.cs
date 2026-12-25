using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkerPresenceReaderTests : IAsyncDisposable
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 4, 9, 0);
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Alice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid MiraConfig = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ItemA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ItemB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private readonly AnichronDbContext db = AnichronDbContexts.InMemory();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EfWorkerPresenceReader Reader => new(db, new EfWorkItemReader(db));

    public async ValueTask DisposeAsync() => await db.DisposeAsync();

    private static Instant At(int seconds) => Now + Duration.FromSeconds(seconds);

    private static WorkerPresence Presence(
        string name,
        Guid? userId,
        int expiresIn,
        WorkKind? abandonedKind = null,
        string? abandonedOwnerName = null,
        long? shortOfSpaceFreeBytes = null)
        => new()
        {
            Name = name,
            UserId = userId,
            LastSeenAt = At(expiresIn - 60),
            ExpiresAt = At(expiresIn),
            AbandonedKind = abandonedKind,
            AbandonedOwnerName = abandonedOwnerName,
            ShortOfSpaceFreeBytes = shortOfSpaceFreeBytes,
        };

    private static WorkItem Claimed(
        Guid id,
        string claimedBy,
        int startedAgo = 60,
        int leaseFor = 30,
        WorkItemStatus status = WorkItemStatus.Running,
        Guid? storageConfigId = null,
        WorkKind kind = WorkKind.TokenCleanup)
        => new()
        {
            Id = id,
            Kind = kind,
            Payload = "{}",
            StorageConfigId = storageConfigId,
            RequestedAt = At(-3600),
            Status = status,
            ClaimedBy = claimedBy,
            StartedAt = At(-startedAgo),
            LeaseUntil = At(leaseFor),
            UpdatedAt = At(-startedAgo),
        };

    private Task SeedAsync(params WorkerPresence[] presences) => SeedAsync(presences, []);

    private async Task SeedAsync(WorkerPresence[] presences, WorkItem[] items)
    {
        db.Users.AddRange(TestUsers.New(id: Mira, username: "mira"), TestUsers.New(id: Alice, username: "alice"));
        db.StorageConfigs.Add(new UserStorageConfig { Id = MiraConfig, UserId = Mira, RootPath = "/data/originals/mira" });
        db.WorkerPresences.AddRange(presences);
        db.WorkItems.AddRange(items);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
    }

    private async Task<WorkerItem?> CurrentAsync(int expiresIn, params WorkItem[] items)
    {
        await SeedAsync([Presence("mira@host", Mira, expiresIn)], items);
        var workers = await Reader.ListAsync(Now, Ct);
        return workers.Should().ContainSingle().Which.Current;
    }

    // ==========================================================================
    // ListAsync
    // ==========================================================================

    [Fact]
    public async Task ListAsync_ReadsEachWorkerWithItsLastBeatAndServedUserAsync()
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn: 30));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().Equal(new WorkerView("mira@host", true, At(-30), "mira", null, null, null));
    }

    [Fact]
    public async Task ListAsync_AnAllUserWorkerServesNoNamedUserAsync()
    {
        await SeedAsync(Presence("*@host", null, expiresIn: 30));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.ServedUser.Should().BeNull();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public async Task ListAsync_AWorkerRunsUntilItsExpiryAsync(int expiresIn, bool running)
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Running.Should().Be(running);
    }

    [Fact]
    public async Task ListAsync_OrdersWorkersByNameAloneAsync()
    {
        await SeedAsync(
            Presence("b-stale@host", Mira, expiresIn: -10),
            Presence("d-running@host", Alice, expiresIn: 10),
            Presence("a-stale@host", Alice, expiresIn: -10),
            Presence("c-running@host", null, expiresIn: 10));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Select(w => w.Name).Should().Equal("a-stale@host", "b-stale@host", "c-running@host", "d-running@host");
    }

    [Fact]
    public async Task ListAsync_ARunningWorkerNamesTheItemItClaimedWithItsOwnerAsync()
    {
        var current = await CurrentAsync(
            30, Claimed(ItemA, "mira@host", storageConfigId: MiraConfig, kind: WorkKind.Crawl));

        current.Should().Be(new WorkerItem(ItemA, WorkKind.Crawl, "mira"));
    }

    [Fact]
    public async Task ListAsync_AnItemWithNoStorageConfigHasNoOwnerAsync()
    {
        var current = await CurrentAsync(30, Claimed(ItemA, "mira@host"));

        current.Should().Be(new WorkerItem(ItemA, WorkKind.TokenCleanup, null));
    }

    [Fact]
    public async Task ListAsync_ARunningWorkerWithNoItemHasNoCurrentAsync()
    {
        var current = await CurrentAsync(30);

        current.Should().BeNull();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public async Task ListAsync_AWorkerNamesAnItemOnlyWhileItRunsAsync(int expiresIn, bool named)
    {
        var current = await CurrentAsync(expiresIn, Claimed(ItemA, "mira@host", leaseFor: 60));

        (current is not null).Should().Be(named);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public async Task ListAsync_AnItemCountsOnlyWhileItsLeaseHoldsAsync(int leaseFor, bool named)
    {
        var current = await CurrentAsync(30, Claimed(ItemA, "mira@host", leaseFor: leaseFor));

        (current is not null).Should().Be(named);
    }

    [Theory]
    [InlineData(WorkItemStatus.Queued)]
    [InlineData(WorkItemStatus.Succeeded)]
    [InlineData(WorkItemStatus.Failed)]
    [InlineData(WorkItemStatus.Cancelled)]
    public async Task ListAsync_OnlyARunningItemIsCurrentAsync(WorkItemStatus status)
    {
        var current = await CurrentAsync(30, Claimed(ItemA, "mira@host", status: status));

        current.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_AnItemACancelIsRequestedForIsStillCurrentAsync()
    {
        var item = Claimed(ItemA, "mira@host");
        item.CancelRequestedAt = At(-5);

        var current = await CurrentAsync(30, item);

        current.Should().NotBeNull();
    }

    [Fact]
    public async Task ListAsync_AnItemAnotherWorkerClaimedIsNotCurrentAsync()
    {
        var current = await CurrentAsync(30, Claimed(ItemA, "alice@host"));

        current.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_AfterARestart_TheLatestStartedItemIsCurrentAsync()
    {
        var current = await CurrentAsync(
            30, Claimed(ItemB, "mira@host", startedAgo: 600), Claimed(ItemA, "mira@host", startedAgo: 60));

        current!.Id.Should().Be(ItemA);
    }

    [Fact]
    public async Task ListAsync_ItemsStartedTogether_TheHigherIdIsCurrentAsync()
    {
        var current = await CurrentAsync(30, Claimed(ItemA, "mira@host"), Claimed(ItemB, "mira@host"));

        current!.Id.Should().Be(ItemB);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ListAsync_AStoppedWorkerThatGaveUpAnItem_ReadsItsKindAndOwnerAsync(int expiresIn)
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn, WorkKind.Crawl, "mira"));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Abandoned.Should().Be(new WorkerAbandoned(WorkKind.Crawl, "mira"));
    }

    [Fact]
    public async Task ListAsync_AStoppedWorkerThatGaveUpAnUnscopedItem_ReadsNoOwnerAsync()
    {
        await SeedAsync(Presence("*@host", null, expiresIn: 0, WorkKind.TokenCleanup));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Abandoned.Should().Be(new WorkerAbandoned(WorkKind.TokenCleanup, null));
    }

    [Fact]
    public async Task ListAsync_ARunningWorker_ReadsNoGivenUpItemAsync()
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn: 1, WorkKind.Crawl, "mira"));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Abandoned.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_AStoppedWorkerThatGaveUpNothing_ReadsNoGivenUpItemAsync()
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn: 0));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Abandoned.Should().BeNull();
    }

    [Theory]
    [InlineData(1, 3_000_000_000L)]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    public async Task ListAsync_ReadsTheShortDisksFreeBytesOnlyWhileTheWorkerRunsAsync(int expiresIn, long? read)
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn, shortOfSpaceFreeBytes: 3_000_000_000));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.ShortOfSpaceFreeBytes.Should().Be(read);
    }

    [Fact]
    public async Task ListAsync_ARunningWorkerWithEnoughSpace_ReadsNoFreeBytesAsync()
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn: 30));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.ShortOfSpaceFreeBytes.Should().BeNull();
    }

    // ==========================================================================
    // IsProxyDiskShortAsync
    // ==========================================================================

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public async Task IsProxyDiskShortAsync_CountsAShortWorkerOnlyWhileItRunsAsync(int expiresIn, bool isShort)
    {
        await SeedAsync(
            Presence("alice@host", Alice, expiresIn: 30),
            Presence("mira@host", Mira, expiresIn, shortOfSpaceFreeBytes: 0));

        (await Reader.IsProxyDiskShortAsync(Now, Ct)).Should().Be(isShort);
    }

    [Fact]
    public async Task IsProxyDiskShortAsync_WithOnlyRunningWorkersThatHaveEnoughSpace_IsFalseAsync()
    {
        await SeedAsync(Presence("alice@host", Alice, expiresIn: 30), Presence("mira@host", Mira, expiresIn: 30));

        (await Reader.IsProxyDiskShortAsync(Now, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task IsProxyDiskShortAsync_WithNoWorkers_IsFalseAsync()
    {
        await SeedAsync();

        (await Reader.IsProxyDiskShortAsync(Now, Ct)).Should().BeFalse();
    }

    // ==========================================================================
    // CoverageAsync
    // ==========================================================================

    [Fact]
    public async Task CoverageAsync_NamesTheUsersRunningPerUserWorkersServeAsync()
    {
        await SeedAsync(
            Presence("mira@one", Mira, expiresIn: 10),
            Presence("mira@two", Mira, expiresIn: 10),
            Presence("alice@host", Alice, expiresIn: 0));

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.AllUsers.Should().BeFalse();
        coverage.Users.Should().BeEquivalentTo([Mira]);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task CoverageAsync_CountsAnAllUserWorkerOnlyWhileItRunsAsync(int expiresIn, bool allUsers)
    {
        await SeedAsync(Presence("*@host", null, expiresIn));

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.AllUsers.Should().Be(allUsers);
        coverage.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task CoverageAsync_WithNoWorkers_ServesNobodyAsync()
    {
        await SeedAsync();

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.Serves(Mira).Should().BeFalse();
    }

    // ==========================================================================
    // WorkerCoverage.Serves
    // ==========================================================================

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void Serves_AnOwnerServedByAnAllUserOrTheirOwnWorker(bool allUsers, bool own, bool served)
        => new WorkerCoverage(allUsers, new HashSet<Guid>([own ? Mira : Alice])).Serves(Mira).Should().Be(served);
}
