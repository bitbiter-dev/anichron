using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.Tests.Integration.Work;

public sealed class WorkItemReaderTests(PostgresServer server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Guid Id(string last) => Guid.Parse($"0000000a-0000-0000-0000-{last}");

    [Fact]
    public async Task ListAsync_PagesThroughTiesAcrossAPageBoundaryInUuidOrderAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var older = WorkDatabase.Start;
        var newer = older + Duration.FromSeconds(1);
        await using (var db = work.CreateDbContext())
        {
            db.WorkItems.AddRange(
                Item(Id("00000000000f"), older),
                Item(Id("0000000000f0"), newer),
                Item(Id("ff0000000000"), newer),
                Item(Id("000000000f00"), newer),
                Item(Id("f00000000000"), older));
            await db.SaveChangesAsync(Ct);
        }

        var pages = new List<IReadOnlyList<Guid>>();
        KeysetCursor? after = null;
        do
        {
            await using var db = work.CreateDbContext();
            var page = await new EfWorkItemReader(db).ListAsync(new WorkItemQuery(null, null, after, Size: 2), Ct);
            pages.Add([.. page.Items.Select(view => view.Id)]);
            after = page.Next;
        }
        while (after is not null && pages.Count < 5);

        pages.Should().SatisfyRespectively(
            first => first.Should().Equal(Id("ff0000000000"), Id("000000000f00")),
            second => second.Should().Equal(Id("0000000000f0"), Id("f00000000000")),
            third => third.Should().Equal(Id("00000000000f")));
    }

    private static WorkItem Item(Guid id, Instant requestedAt)
        => new()
        {
            Id = id,
            Kind = WorkKind.TokenCleanup,
            Payload = "{}",
            RequestedAt = requestedAt,
            Status = WorkItemStatus.Queued,
            UpdatedAt = requestedAt,
        };
}
