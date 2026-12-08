using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkItemReaderScheduleRunsTests : IAsyncDisposable
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 7, 12, 0);
    private static readonly Guid ItemA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ItemB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ItemC = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private readonly AnichronDbContext db = AnichronDbContexts.InMemory();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() => await db.DisposeAsync();

    private static Instant At(int hours) => Now + Duration.FromHours(hours);

    private static WorkItem Item(string? key, WorkItemStatus status, Instant? finishedAt = null, Guid? id = null, int requestedAt = -10)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            Kind = WorkKind.Crawl,
            Payload = "{}",
            DedupKey = key,
            RequestedAt = At(requestedAt),
            Status = status,
            FinishedAt = finishedAt,
            UpdatedAt = At(requestedAt),
        };

    private async Task<IReadOnlyDictionary<string, ScheduleRun>> RunsAsync(params WorkItem[] items)
    {
        db.WorkItems.AddRange(items);
        await db.SaveChangesAsync(Ct);
        return await new EfWorkItemReader(db).ScheduleRunsAsync(["crawl:a", "crawl:b"], Ct);
    }

    [Fact]
    public async Task ScheduleRunsAsync_NoItemCarriesAKey_AnswersNeverForItAsync()
        => (await RunsAsync(Item("crawl:other", WorkItemStatus.Running), Item(null, WorkItemStatus.Queued)))
            .Should().Equal(new Dictionary<string, ScheduleRun>
            {
                ["crawl:a"] = ScheduleRun.Never,
                ["crawl:b"] = ScheduleRun.Never,
            });

    [Theory]
    [InlineData(WorkItemStatus.Succeeded)]
    [InlineData(WorkItemStatus.Failed)]
    [InlineData(WorkItemStatus.Cancelled)]
    public async Task ScheduleRunsAsync_FinishedItems_AnswersTheLatestFinishWhateverItsOutcomeAsync(WorkItemStatus status)
        => (await RunsAsync(
                Item("crawl:a", WorkItemStatus.Succeeded, At(-5)),
                Item("crawl:a", status, At(-2)),
                Item("crawl:a", WorkItemStatus.Succeeded, At(-8)),
                Item("crawl:b", WorkItemStatus.Succeeded, At(-1))))
            ["crawl:a"].Should().Be(new ScheduleRun(At(-2), null));

    [Theory]
    [InlineData(WorkItemStatus.Queued)]
    [InlineData(WorkItemStatus.Running)]
    public async Task ScheduleRunsAsync_AnActiveItem_AnswersItAsync(WorkItemStatus status)
        => (await RunsAsync(Item("crawl:a", status, id: ItemA), Item("crawl:a", WorkItemStatus.Failed, At(-3))))
            ["crawl:a"].Should().Be(new ScheduleRun(At(-3), ItemA));

    [Fact]
    public async Task ScheduleRunsAsync_ARunningAndAQueuedItem_AnswersTheRunningOneAsync()
        => (await RunsAsync(
                Item("crawl:a", WorkItemStatus.Queued, id: ItemA, requestedAt: -9),
                Item("crawl:a", WorkItemStatus.Running, id: ItemB, requestedAt: -1)))
            ["crawl:a"].ActiveItemId.Should().Be(ItemB);

    [Fact]
    public async Task ScheduleRunsAsync_TwoQueuedItems_AnswersTheOldestRequestAsync()
        => (await RunsAsync(
                Item("crawl:a", WorkItemStatus.Queued, id: ItemB, requestedAt: -1),
                Item("crawl:a", WorkItemStatus.Queued, id: ItemA, requestedAt: -9),
                Item("crawl:a", WorkItemStatus.Queued, id: ItemC, requestedAt: -5)))
            ["crawl:a"].ActiveItemId.Should().Be(ItemA);

    [Fact]
    public async Task ScheduleRunsAsync_AKeyAskedTwice_AnswersItOnceAsync()
    {
        var runs = await new EfWorkItemReader(db).ScheduleRunsAsync(["crawl:a", "crawl:a"], Ct);

        runs.Should().ContainSingle().Which.Key.Should().Be("crawl:a");
    }

    [Fact]
    public void ScheduleRunsQuery_GroupsTheKeysItemsInOneQuery()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var sql = EfWorkItemReader.ScheduleRunsQuery(context, ["crawl:a"]).ToQueryString();

        sql.Should().MatchRegex(@"GROUP BY \w+\.""DedupKey""")
           .And.MatchRegex(@"max\(\w+\.""FinishedAt""\)")
           .And.Contain("@active={ 'Queued', 'Running' }")
           .And.MatchRegex(@"\w+\.""Status"" = ANY \(@active\)")
           .And.MatchRegex("LIMIT 1");
    }
}
