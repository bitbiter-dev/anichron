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
        db.Users.AddRange(new User { SecurityStamp = Guid.Empty, Id = AdminId, Username = "alice" }, new User { SecurityStamp = Guid.Empty, Id = OwnerId, Username = "mira" });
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

    private static WorkItem Finished(Guid id, int finishedAt, WorkItemStatus status = WorkItemStatus.Succeeded, int requestedAt = 0)
    {
        var item = Item(id, requestedAt: requestedAt, updatedAt: finishedAt, status: status);
        item.FinishedAt = At(finishedAt);
        return item;
    }

    private static WorkItemQuery Active(KeysetCursor? after = null, int size = 10) => new(WorkItemGroup.Active, after, size);

    private static WorkItemQuery FinishedGroup(KeysetCursor? after = null, int size = 10) => new(WorkItemGroup.Finished, after, size);

    [Fact]
    public async Task ListAsync_Active_PutsRunningFirstThenQueuedEachOldestRequestFirstAsync()
    {
        var fourth = Guid.Parse("77777777-7777-7777-7777-777777777777");
        await SeedAsync(
            Item(First, requestedAt: 4, status: WorkItemStatus.Queued),
            Item(Second, requestedAt: 3, status: WorkItemStatus.Running),
            Item(Third, requestedAt: 1, status: WorkItemStatus.Queued),
            Item(fourth, requestedAt: 2, status: WorkItemStatus.Running));

        var page = await Reader().ListAsync(Active(), Ct);

        Ids(page.Items).Should().Equal(fourth, Second, Third, First);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_Active_LeavesOutFinishedItemsAsync()
    {
        await SeedAsync(
            Finished(First, finishedAt: 5),
            Finished(Second, finishedAt: 6, status: WorkItemStatus.Failed),
            Finished(Third, finishedAt: 7, status: WorkItemStatus.Cancelled));

        (await Reader().ListAsync(Active(), Ct)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ListAsync_Active_SameRequestTime_PutsTheSmallerIdFirstAsync()
    {
        await SeedAsync(
            Item(Second, requestedAt: 1, status: WorkItemStatus.Running),
            Item(First, requestedAt: 1, status: WorkItemStatus.Running),
            Item(Third, requestedAt: 1));
        var fourth = Guid.Parse("00000000-0000-0000-0000-000000000004");
        await SeedAsync(Item(fourth, requestedAt: 1));

        var page = await Reader().ListAsync(Active(), Ct);

        Ids(page.Items).Should().Equal(First, Second, fourth, Third);
    }

    [Fact]
    public async Task ListAsync_Active_FirstPageHoldsEveryRunningItemAndAPageOfQueuedOnesAsync()
    {
        var fourth = Guid.Parse("77777777-7777-7777-7777-777777777777");
        await SeedAsync(
            Item(First, requestedAt: 1, status: WorkItemStatus.Running),
            Item(Second, requestedAt: 2, status: WorkItemStatus.Running),
            Item(Third, requestedAt: 3),
            Item(fourth, requestedAt: 4));

        var page = await Reader().ListAsync(Active(size: 1), Ct);

        Ids(page.Items).Should().Equal(First, Second, Third);
        page.Next.Should().Be(new KeysetCursor(At(3), Third));
    }

    [Fact]
    public async Task ListAsync_Active_AfterACursor_HoldsOnlyTheQueuedItemsAfterItAsync()
    {
        var fourth = Guid.Parse("77777777-7777-7777-7777-777777777777");
        await SeedAsync(
            Item(First, requestedAt: 1, status: WorkItemStatus.Running),
            Item(Second, requestedAt: 2),
            Item(Third, requestedAt: 2),
            Item(fourth, requestedAt: 3));

        var page = await Reader().ListAsync(Active(new KeysetCursor(At(2), Second)), Ct);

        Ids(page.Items).Should().Equal(Third, fourth);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_Active_KeysetPages_CoverTheQueuedItemsWithoutGapsOrRepeatsAsync()
    {
        var ids = Enumerable.Range(1, 7).Select(n => Guid.Parse($"{n}{n}{n}{n}{n}{n}{n}{n}-0000-0000-0000-000000000000")).ToList();
        int[] requested = [0, 0, 2, 2, 2, 1, 1];
        await SeedAsync([.. ids.Zip(requested, (id, at) => Item(id, requestedAt: at))]);
        var reader = Reader();

        var all = new List<Guid>();
        KeysetCursor? after = null;
        do
        {
            var page = await reader.ListAsync(Active(after, size: 2), Ct);
            all.AddRange(Ids(page.Items));
            after = page.Next;
        }
        while (after is not null && all.Count < 10);

        all.Should().Equal(ids[0], ids[1], ids[5], ids[6], ids[2], ids[3], ids[4]);
    }

    [Fact]
    public async Task ListAsync_Finished_ReturnsFinishedItemsLatestFinishFirstAsync()
    {
        var fourth = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var fifth = Guid.Parse("88888888-8888-8888-8888-888888888888");
        await SeedAsync(
            Finished(First, finishedAt: 7, requestedAt: 1),
            Finished(Second, finishedAt: 9, status: WorkItemStatus.Failed, requestedAt: 0),
            Finished(Third, finishedAt: 8, status: WorkItemStatus.Cancelled, requestedAt: 5),
            Item(fourth, requestedAt: 10, status: WorkItemStatus.Running),
            Item(fifth, requestedAt: 11));

        var page = await Reader().ListAsync(FinishedGroup(), Ct);

        Ids(page.Items).Should().Equal(Second, Third, First);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ListAsync_Finished_SameFinishTime_PutsTheLargerIdFirstAsync()
    {
        await SeedAsync(Finished(First, finishedAt: 5), Finished(Second, finishedAt: 5));

        var page = await Reader().ListAsync(FinishedGroup(), Ct);

        Ids(page.Items).Should().Equal(Second, First);
    }

    [Fact]
    public async Task ListAsync_Finished_MoreThanAPage_PointsAtItsLastItemsFinishAsync()
    {
        await SeedAsync(Finished(First, finishedAt: 5, requestedAt: 3), Finished(Second, finishedAt: 6, requestedAt: 2), Finished(Third, finishedAt: 7, requestedAt: 1));

        var page = await Reader().ListAsync(FinishedGroup(size: 2), Ct);

        Ids(page.Items).Should().Equal(Third, Second);
        page.Next.Should().Be(new KeysetCursor(At(6), Second));
    }

    [Fact]
    public async Task ListAsync_Finished_AfterACursor_StartsWithTheNextItemInOrderAsync()
    {
        var fourth = Guid.Parse("44444444-4444-4444-4444-444444444444");
        await SeedAsync(Finished(First, finishedAt: 6), Finished(Second, finishedAt: 6), Finished(Third, finishedAt: 6), Finished(fourth, finishedAt: 5));

        var page = await Reader().ListAsync(FinishedGroup(new KeysetCursor(At(6), Second)), Ct);

        Ids(page.Items).Should().Equal(First, fourth);
    }

    [Fact]
    public void RunningQuery_OrdersOldestRequestFirstInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.RunningQuery(db).ToQueryString();

        sql.Should().MatchRegex(@"WHERE \w+\.""Status"" = 'Running'")
           .And.MatchRegex(@"ORDER BY \w+\.""RequestedAt"", \w+\.""Id""\s*$")
           .And.NotContain("LIMIT @");
    }

    [Fact]
    public void QueuedQuery_PagesOldestRequestFirstByKeysetInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.QueuedQuery(db, new KeysetCursor(At(1), First), 21).ToQueryString();

        sql.Should().MatchRegex(@"\w+\.""Status"" = 'Queued' AND \(\w+\.""RequestedAt"" > @cursor_At OR \(\w+\.""RequestedAt"" = @cursor_At AND \w+\.""Id"" > @cursor_Id\)\)")
           .And.MatchRegex(@"ORDER BY \w+\.""RequestedAt"", \w+\.""Id""\s+LIMIT @p");
    }

    [Fact]
    public void FinishedQuery_PagesLatestFinishFirstByKeysetInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.FinishedQuery(db, new KeysetCursor(At(1), First), 21).ToQueryString();

        sql.Should().Contain("@statuses={ 'Succeeded', 'Failed', 'Cancelled' }")
           .And.MatchRegex(@"\w+\.""Status"" = ANY \(@statuses\)")
           .And.MatchRegex(@"\w+\.""FinishedAt"" < @cursor_At OR \(\w+\.""FinishedAt"" = @cursor_At AND \w+\.""Id"" < @cursor_Id\)")
           .And.MatchRegex(@"ORDER BY \w+\.""FinishedAt"" DESC, \w+\.""Id"" DESC\s+LIMIT @p")
           .And.NotContain("COUNT");
    }

    // ==========================================================================
    // CountsAsync
    // ==========================================================================

    [Fact]
    public async Task CountsAsync_CountsEachGroupAsync()
    {
        var fourth = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var fifth = Guid.Parse("88888888-8888-8888-8888-888888888888");
        var sixth = Guid.Parse("99999999-9999-9999-9999-999999999999");
        await SeedAsync(
            Item(First, status: WorkItemStatus.Queued),
            Item(Second, status: WorkItemStatus.Running),
            Finished(Third, finishedAt: 1),
            Finished(fourth, finishedAt: 1, status: WorkItemStatus.Failed),
            Finished(fifth, finishedAt: 1, status: WorkItemStatus.Cancelled),
            Finished(sixth, finishedAt: 1));

        (await Reader().CountsAsync(Ct)).Should().Be(new WorkItemCounts(Active: 2, Finished: 4));
    }

    [Fact]
    public async Task CountsAsync_NoItems_CountsNothingAsync()
        => (await Reader().CountsAsync(Ct)).Should().Be(new WorkItemCounts(0, 0));

    [Fact]
    public void GroupQuery_CountsInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        EfWorkItemReader.GroupQuery(db, WorkItemGroup.Active).ToQueryString()
            .Should().Contain("@statuses={ 'Queued', 'Running' }")
            .And.MatchRegex(@"\w+\.""Status"" = ANY \(@statuses\)");
        EfWorkItemReader.GroupQuery(db, WorkItemGroup.Finished).ToQueryString()
            .Should().Contain("@statuses={ 'Succeeded', 'Failed', 'Cancelled' }");
    }

    [Fact]
    public void Statuses_EveryStatusIsInExactlyOneGroup()
        => Enum.GetValues<WorkItemGroup>().SelectMany(group => group.Statuses())
            .Should().BeEquivalentTo(Enum.GetValues<WorkItemStatus>()).And.OnlyHaveUniqueItems();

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

        var listed = await Reader().ListAsync(Active(), Ct);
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

    // ==========================================================================
    // CurrentByClaimantAsync
    // ==========================================================================

    private static WorkItem Claimed(Guid id, string? claimedBy, int startedAt = 0)
    {
        var item = Item(id, status: WorkItemStatus.Running);
        item.ClaimedBy = claimedBy;
        item.StartedAt = At(startedAt);
        item.LeaseUntil = At(60);
        return item;
    }

    [Fact]
    public async Task CurrentByClaimantAsync_NamesEachClaimantsItemAsync()
    {
        await SeedAsync(Claimed(First, "mira@host"), Claimed(Second, "alice@host"));

        var current = await Reader().CurrentByClaimantAsync(At(0), Ct);

        current.ToDictionary(pair => pair.Key, pair => pair.Value.Id)
            .Should().BeEquivalentTo(new Dictionary<string, Guid> { ["mira@host"] = First, ["alice@host"] = Second });
    }

    [Fact]
    public async Task CurrentByClaimantAsync_SkipsARunningItemNobodyClaimedAsync()
    {
        await SeedAsync(Claimed(First, null), Claimed(Second, "mira@host"));

        var current = await Reader().CurrentByClaimantAsync(At(0), Ct);

        current.Keys.Should().Equal("mira@host");
    }

    // ==========================================================================
    // RunningByConfigAsync
    // ==========================================================================

    private static WorkItem OfConfig(Guid id, Guid? configId, WorkItemStatus status)
    {
        var item = Item(id, status: status);
        item.StorageConfigId = configId;
        return item;
    }

    [Fact]
    public async Task RunningByConfigAsync_NamesTheRunningItemOfEachConfigAskedAboutAsync()
    {
        var asked = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var notAsked = Guid.Parse("88888888-8888-8888-8888-888888888888");
        await SeedAsync(
            OfConfig(First, ConfigId, WorkItemStatus.Running),
            OfConfig(Second, asked, WorkItemStatus.Queued),
            OfConfig(Third, notAsked, WorkItemStatus.Running),
            OfConfig(Guid.NewGuid(), null, WorkItemStatus.Running),
            OfConfig(Guid.NewGuid(), asked, WorkItemStatus.Succeeded));

        var running = await Reader().RunningByConfigAsync([ConfigId, asked], Ct);

        running.Should().BeEquivalentTo(new Dictionary<Guid, Guid> { [ConfigId] = First });
    }
}
