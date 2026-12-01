using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkItemReaderTests
{
    private static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);
    private static readonly Guid First = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Second = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Third = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ConfigId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid AdminId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OwnerId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private readonly string database = Guid.NewGuid().ToString();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => Start + Duration.FromSeconds(seconds);

    private AnichronDbContext Context() => AnichronDbContexts.InMemory(database);

    private EfWorkItemReader Reader() => new(Context());

    private async Task SeedUsersAsync()
    {
        await using var db = Context();
        db.Users.AddRange(new User { Id = AdminId, Username = "alice" }, new User { Id = OwnerId, Username = "mira" });
        db.StorageConfigs.Add(new UserStorageConfig { Id = ConfigId, UserId = OwnerId, RootPath = "/data/originals/mira" });
        await db.SaveChangesAsync(Ct);
    }

    private async Task SeedAsync(params WorkItem[] items)
    {
        await using var db = Context();
        db.WorkItems.AddRange(items);
        await db.SaveChangesAsync(Ct);
    }

    private static WorkItem Item(
        Guid id,
        int requestedAt = 0,
        int? updatedAt = null,
        WorkItemStatus status = WorkItemStatus.Queued,
        WorkKind kind = WorkKind.TokenCleanup)
        => new()
        {
            Id = id,
            Kind = kind,
            Payload = "{}",
            RequestedAt = At(requestedAt),
            Status = status,
            UpdatedAt = At(updatedAt ?? requestedAt),
        };

    private static IEnumerable<Guid> Ids(IEnumerable<WorkItemView> views) => views.Select(v => v.Id);

    // ==========================================================================
    // ListAsync
    // ==========================================================================

    [Fact]
    public async Task ListAsync_NoFilter_ReturnsEveryItemNewestRequestFirstAsync()
    {
        await SeedAsync(Item(First, requestedAt: 1), Item(Second, requestedAt: 3), Item(Third, requestedAt: 2));

        var page = await Reader().ListAsync(new WorkItemQuery(null, null, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(Second, Third, First);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_OrdersByRequestTimeNotByLastChangeAsync()
    {
        await SeedAsync(Item(First, requestedAt: 1, updatedAt: 50), Item(Second, requestedAt: 2, updatedAt: 2));

        var page = await Reader().ListAsync(new WorkItemQuery(null, null, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(Second, First);
    }

    [Fact]
    public async Task ListAsync_SameRequestTime_PutsTheLargerIdFirstAsync()
    {
        await SeedAsync(Item(First, requestedAt: 1), Item(Second, requestedAt: 1));

        var page = await Reader().ListAsync(new WorkItemQuery(null, null, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(Second, First);
    }

    [Fact]
    public async Task ListAsync_MoreThanAPage_TakesThePageSizeAndPointsAtItsLastItemAsync()
    {
        await SeedAsync(Item(First, requestedAt: 1), Item(Second, requestedAt: 2), Item(Third, requestedAt: 3));

        var page = await Reader().ListAsync(new WorkItemQuery(null, null, After: null, Size: 2), Ct);

        Ids(page.Items).Should().Equal(Third, Second);
        page.Next.Should().Be(new KeysetCursor(At(2), Second));
    }

    [Fact]
    public async Task ListAsync_AfterACursor_StartsWithTheNextItemInOrderAsync()
    {
        var fourth = Guid.Parse("44444444-4444-4444-4444-444444444444");
        await SeedAsync(
            Item(First, requestedAt: 2), Item(Second, requestedAt: 2), Item(Third, requestedAt: 2), Item(fourth, requestedAt: 1));

        var page = await Reader().ListAsync(new WorkItemQuery(null, null, new KeysetCursor(At(2), Second), Size: 10), Ct);

        Ids(page.Items).Should().Equal(First, fourth);
    }

    [Fact]
    public async Task ListAsync_KeysetPages_CoverTheItemsWithoutGapsOrRepeatsAsync()
    {
        var ids = Enumerable.Range(1, 7).Select(n => Guid.Parse($"{n}{n}{n}{n}{n}{n}{n}{n}-0000-0000-0000-000000000000")).ToList();
        int[] requested = [0, 0, 2, 2, 2, 1, 1];
        await SeedAsync([.. ids.Zip(requested, (id, at) => Item(id, requestedAt: at))]);
        var reader = Reader();

        var all = new List<Guid>();
        KeysetCursor? after = null;
        do
        {
            var page = await reader.ListAsync(new WorkItemQuery(null, null, after, Size: 2), Ct);
            all.AddRange(Ids(page.Items));
            after = page.Next;
        }
        while (after is not null && all.Count < 10);

        all.Should().Equal(ids[4], ids[3], ids[2], ids[6], ids[5], ids[1], ids[0]);
    }

    [Fact]
    public async Task ListAsync_StatusFilter_ReturnsOnlyThatStatusAsync()
    {
        await SeedAsync(
            Item(First, requestedAt: 1, status: WorkItemStatus.Running),
            Item(Second, requestedAt: 2, status: WorkItemStatus.Failed),
            Item(Third, requestedAt: 3, status: WorkItemStatus.Running));

        var page = await Reader().ListAsync(new WorkItemQuery(WorkItemStatus.Running, null, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(Third, First);
    }

    [Fact]
    public async Task ListAsync_KindFilter_ReturnsOnlyThatKindAsync()
    {
        await SeedAsync(
            Item(First, requestedAt: 1, kind: WorkKind.Crawl),
            Item(Second, requestedAt: 2, kind: WorkKind.TokenCleanup),
            Item(Third, requestedAt: 3, kind: WorkKind.Crawl));

        var page = await Reader().ListAsync(new WorkItemQuery(null, WorkKind.Crawl, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(Third, First);
    }

    [Fact]
    public async Task ListAsync_StatusAndKindFilters_BothApplyAsync()
    {
        await SeedAsync(
            Item(First, requestedAt: 1, status: WorkItemStatus.Running, kind: WorkKind.Crawl),
            Item(Second, requestedAt: 2, status: WorkItemStatus.Running, kind: WorkKind.TokenCleanup),
            Item(Third, requestedAt: 3, status: WorkItemStatus.Failed, kind: WorkKind.Crawl));

        var page = await Reader().ListAsync(new WorkItemQuery(WorkItemStatus.Running, WorkKind.Crawl, After: null, Size: 10), Ct);

        Ids(page.Items).Should().Equal(First);
    }

    [Fact]
    public void ListQuery_PagesByKeysetInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.ListQuery(db, new WorkItemQuery(null, null, new KeysetCursor(At(1), First), 20), 21).ToQueryString();

        sql.Should().MatchRegex(@"\w+\.""RequestedAt"" < @cursor_At OR \(\w+\.""RequestedAt"" = @cursor_At AND \w+\.""Id"" < @cursor_Id\)")
           .And.MatchRegex(@"ORDER BY \w+\.""RequestedAt"" DESC, \w+\.""Id"" DESC\s+LIMIT @p")
           .And.NotContain("COUNT");
    }

    // ==========================================================================
    // FindAsync
    // ==========================================================================

    [Fact]
    public async Task FindAsync_KnownId_ReturnsEveryShownFieldAsync()
    {
        await SeedUsersAsync();
        await SeedAsync(new WorkItem
        {
            Id = First,
            Kind = WorkKind.Crawl,
            Payload = /*lang=json,strict*/ """{"storageConfigId": "44444444-4444-4444-4444-444444444444"}""",
            DedupKey = "crawl:44444444",
            StorageConfigId = ConfigId,
            RequestedBy = AdminId,
            RequestedAt = At(1),
            Status = WorkItemStatus.Succeeded,
            Attempt = 2,
            Stalls = 1,
            ClaimedBy = "all@host",
            StartedAt = At(2),
            LeaseUntil = At(62),
            FinishedAt = At(9),
            UpdatedAt = At(9),
            ProgressDone = 7,
            ProgressTotal = 8,
            Result = /*lang=json,strict*/ """{"found": 8}""",
            Error = "an earlier error",
            CancelRequestedAt = At(5),
        });

        var view = await Reader().FindAsync(First, Ct);

        view.Should().Be(new WorkItemView(
            First, WorkKind.Crawl, ConfigId, AdminId, "alice", "mira", At(1), WorkItemStatus.Succeeded, 2, 1, "all@host",
            At(2), At(9), At(9), new WorkProgress(7, 8), /*lang=json,strict*/ """{"found": 8}""", "an earlier error",
            At(5)));
    }

    [Fact]
    public async Task FindAsync_ScheduledUnscopedItem_NamesNoOneAsync()
    {
        await SeedUsersAsync();
        await SeedAsync(Item(First));

        var view = await Reader().FindAsync(First, Ct);

        view.Should().NotBeNull();
        (view.RequestedByName, view.OwnerName).Should().Be((null, null));
    }

    [Fact]
    public async Task FindAsync_RequesterAndConfigGone_NamesNoOneAsync()
    {
        var item = Item(First);
        item.RequestedBy = AdminId;
        item.StorageConfigId = ConfigId;
        await SeedAsync(item);

        var view = await Reader().FindAsync(First, Ct);

        view.Should().NotBeNull();
        (view.RequestedByName, view.OwnerName).Should().Be((null, null));
    }

    [Fact]
    public async Task ListAndUpdatedSince_NameTheRequesterAndOwnerAsync()
    {
        await SeedUsersAsync();
        var item = Item(First, updatedAt: 11);
        item.RequestedBy = OwnerId;
        item.StorageConfigId = ConfigId;
        await SeedAsync(item);

        var listed = await Reader().ListAsync(new WorkItemQuery(null, null, After: null, Size: 10), Ct);
        var changed = await Reader().UpdatedSinceAsync(At(10), Ct);

        listed.Items.Concat(changed).Select(v => (v.RequestedByName, v.OwnerName))
            .Should().Equal(("mira", "mira"), ("mira", "mira"));
    }

    [Fact]
    public async Task FindAsync_UnknownId_ReturnsNullAsync()
    {
        await SeedAsync(Item(First));

        (await Reader().FindAsync(Second, Ct)).Should().BeNull();
    }

    // ==========================================================================
    // UpdatedSinceAsync
    // ==========================================================================

    [Fact]
    public async Task UpdatedSinceAsync_ReturnsItemsChangedStrictlyAfterInChangeOrderAsync()
    {
        await SeedAsync(
            Item(First, updatedAt: 12),
            Item(Second, updatedAt: 10),
            Item(Third, updatedAt: 11));

        var changed = await Reader().UpdatedSinceAsync(At(10), Ct);

        Ids(changed).Should().Equal(Third, First);
    }

    [Fact]
    public async Task UpdatedSinceAsync_SameChangeTime_PutsTheSmallerIdFirstAsync()
    {
        await SeedAsync(Item(Second, updatedAt: 11), Item(First, updatedAt: 11));

        var changed = await Reader().UpdatedSinceAsync(At(10), Ct);

        Ids(changed).Should().Equal(First, Second);
    }

    [Fact]
    public void UpdatedSinceAsync_OnPostgres_FiltersAndOrdersInTheQuery()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.UpdatedSinceQuery(db, At(10)).ToQueryString();

        sql.Should().Contain("""WHERE w."UpdatedAt" > @since""")
           .And.Contain("""ORDER BY w."UpdatedAt", w."Id" """.TrimEnd());
    }

    // ==========================================================================
    // LatestUpdateAsync
    // ==========================================================================

    [Fact]
    public async Task LatestUpdateAsync_ReturnsTheNewestChangeTimeAsync()
    {
        await SeedAsync(Item(First, updatedAt: 12), Item(Second, updatedAt: 30), Item(Third, updatedAt: 11));

        (await Reader().LatestUpdateAsync(Ct)).Should().Be(At(30));
    }

    [Fact]
    public async Task LatestUpdateAsync_NoItems_ReturnsNullAsync()
        => (await Reader().LatestUpdateAsync(Ct)).Should().BeNull();
}
