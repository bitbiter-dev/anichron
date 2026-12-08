using Anichron.API.Endpoints;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class WorkScheduleEndpointsTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 7, 12, 0);
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Alice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid MiraPhotos = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid MiraPhone = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid AlicePhotos = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid Item = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private readonly IWorkScheduleReader schedules = Substitute.For<IWorkScheduleReader>();
    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    public WorkScheduleEndpointsTests()
    {
        clock.GetCurrentInstant().Returns(Now);
        workers.CoverageAsync(Now, Arg.Any<CancellationToken>()).Returns(new WorkerCoverage(false, new HashSet<Guid> { Mira }));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ScheduleLine Line(Guid configId, string rootPath, Guid ownerId, string owner, ScheduleTime time)
        => new(new ActiveConfigWithOwner(configId, rootPath, ownerId, owner), time);

    [Fact]
    public async Task ListAsync_PerConfigKind_NamesOwnersCoverageAndTheRootOnlyOfAnOwnerWithSeveralConfigsAsync()
    {
        schedules.ListAsync(Now, Ct).Returns([
            new KindSchedule(WorkKind.Crawl, Duration.FromHours(4), [
                Line(AlicePhotos, "/data/originals/alice", Alice, "alice", new ScheduleTime(null, ScheduleState.Due, null)),
                Line(MiraPhone, "/data/originals/mira/phone", Mira, "mira", new ScheduleTime(Now + Duration.FromHours(1), ScheduleState.Upcoming, null)),
                Line(MiraPhotos, "/data/originals/mira/photos", Mira, "mira", new ScheduleTime(Now - Duration.FromHours(1), ScheduleState.Active, Item)),
            ]),
        ]);

        var result = await WorkScheduleEndpoints.ListAsync(schedules, workers, clock, Ct);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(new WorkScheduleDto("Crawl", 4, [
            new WorkScheduleLineDto("alice", AlicePhotos, null, null, "Due", null, false),
            new WorkScheduleLineDto("mira", MiraPhone, "/data/originals/mira/phone", Now + Duration.FromHours(1), "Upcoming", null, true),
            new WorkScheduleLineDto("mira", MiraPhotos, "/data/originals/mira/photos", Now - Duration.FromHours(1), "Active", Item, true),
        ]));
    }

    [Fact]
    public async Task ListAsync_MaintenanceKind_HasOneLineWithNoOwnerAndNoCoverageAsync()
    {
        schedules.ListAsync(Now, Ct).Returns([
            new KindSchedule(WorkKind.TokenCleanup, Duration.FromHours(24), [
                new ScheduleLine(null, new ScheduleTime(Now + Duration.FromHours(20), ScheduleState.Upcoming, null)),
            ]),
        ]);

        var result = await WorkScheduleEndpoints.ListAsync(schedules, workers, clock, Ct);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(new WorkScheduleDto("TokenCleanup", 24, [
            new WorkScheduleLineDto(null, null, null, Now + Duration.FromHours(20), "Upcoming", null, null),
        ]));
    }

    [Fact]
    public async Task ListAsync_KeepsTheReadersKindOrderAsync()
    {
        schedules.ListAsync(Now, Ct).Returns([
            new KindSchedule(WorkKind.Crawl, Duration.FromHours(6), []),
            new KindSchedule(WorkKind.WorkItemRetention, Duration.FromHours(743), []),
        ]);

        var result = await WorkScheduleEndpoints.ListAsync(schedules, workers, clock, Ct);

        result.Value!.Select(kind => (kind.Kind, kind.IntervalHours)).Should().Equal(("Crawl", 6), ("WorkItemRetention", 743));
    }
}
