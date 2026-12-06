using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.Tests.Integration.Work;

public sealed class WorkItemReaderTests(PostgresServer server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Guid Id(string last) => Guid.Parse($"0000000a-0000-0000-0000-{last}");

    [Fact]
    public async Task ListAsync_Finished_PagesThroughTiesAcrossAPageBoundaryInUuidOrderAsync()
    {
        var pages = await PagesAsync(WorkItemGroup.Finished, WorkItemStatus.Succeeded);

        pages.Should().SatisfyRespectively(
            first => first.Should().Equal(Id("ff0000000000"), Id("000000000f00")),
            second => second.Should().Equal(Id("0000000000f0"), Id("f00000000000")),
            third => third.Should().Equal(Id("00000000000f")));
    }

    [Fact]
    public async Task ListAsync_Active_PagesThroughQueuedTiesAcrossAPageBoundaryInUuidOrderAsync()
    {
        var pages = await PagesAsync(WorkItemGroup.Active, WorkItemStatus.Queued);

        pages.Should().SatisfyRespectively(
            first => first.Should().Equal(Id("00000000000f"), Id("f00000000000")),
            second => second.Should().Equal(Id("0000000000f0"), Id("000000000f00")),
            third => third.Should().Equal(Id("ff0000000000")));
    }

    private async Task<List<IReadOnlyList<Guid>>> PagesAsync(WorkItemGroup group, WorkItemStatus status)
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var older = WorkDatabase.Start;
        var newer = older + Duration.FromSeconds(1);
        await using (var db = work.CreateDbContext())
        {
            db.WorkItems.AddRange(
                Item(Id("00000000000f"), older, status),
                Item(Id("0000000000f0"), newer, status),
                Item(Id("ff0000000000"), newer, status),
                Item(Id("000000000f00"), newer, status),
                Item(Id("f00000000000"), older, status));
            await db.SaveChangesAsync(Ct);
        }

        var pages = new List<IReadOnlyList<Guid>>();
        KeysetCursor? after = null;
        do
        {
            await using var db = work.CreateDbContext();
            var page = await new EfWorkItemReader(db).ListAsync(new WorkItemQuery(group, after, Size: 2), Ct);
            pages.Add([.. page.Items.Select(view => view.Id)]);
            after = page.Next;
        }
        while (after is not null && pages.Count < 5);

        return pages;
    }

    private static WorkItem Item(Guid id, Instant at, WorkItemStatus status)
        => new()
        {
            Id = id,
            Kind = WorkKind.TokenCleanup,
            Payload = "{}",
            RequestedAt = at,
            Status = status,
            FinishedAt = status == WorkItemStatus.Queued ? null : at,
            UpdatedAt = at,
        };
}
