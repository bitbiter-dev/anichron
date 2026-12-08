using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;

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
    private readonly IWorkScheduleService service = Substitute.For<IWorkScheduleService>();

    public WorkScheduleEndpointsTests()
    {
        clock.GetCurrentInstant().Returns(Now);
        workers.CoverageAsync(Now, Arg.Any<CancellationToken>()).Returns(new WorkerCoverage(false, new HashSet<Guid> { Mira }));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ScheduleLine Line(Guid configId, string rootPath, Guid ownerId, string owner, ScheduleTime time)
        => new(new EnabledConfigWithOwner(configId, rootPath, ownerId, owner), time);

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

    private Task<Results<Ok<WorkScheduleDto>, ValidationProblem, NotFound>> SetAsync(string kind, int hours)
        => WorkScheduleEndpoints.SetIntervalAsync(kind, new SetWorkScheduleIntervalRequest(hours), service, schedules, workers, clock, Ct);

    [Theory]
    [InlineData(1)]
    [InlineData(28)]
    [InlineData(743)]
    public async Task SetIntervalAsync_HoursWithinBounds_SetsThemAndAnswersTheKindAsReadAfterwardsAsync(int hours)
    {
        service.SetIntervalAsync(WorkKind.TokenCleanup, hours, Ct).Returns(true);
        schedules.ListAsync(Now, Ct).Returns([
            new KindSchedule(WorkKind.Crawl, Duration.FromHours(4), []),
            new KindSchedule(WorkKind.TokenCleanup, Duration.FromHours(hours), [
                new ScheduleLine(null, new ScheduleTime(Now + Duration.FromHours(3), ScheduleState.Upcoming, null)),
            ]),
        ]);

        var result = await SetAsync("TokenCleanup", hours);

        result.Result.Should().BeOfType<Ok<WorkScheduleDto>>()
            .Which.Value.Should().BeEquivalentTo(new WorkScheduleDto("TokenCleanup", hours, [
                new WorkScheduleLineDto(null, null, null, Now + Duration.FromHours(3), "Upcoming", null, null),
            ]));
        await service.Received(1).SetIntervalAsync(WorkKind.TokenCleanup, hours, Ct);
    }

    [Fact]
    public async Task SetIntervalAsync_PerConfigKind_NamesCoverageAsTheListDoesAsync()
    {
        service.SetIntervalAsync(WorkKind.Crawl, 6, Ct).Returns(true);
        schedules.ListAsync(Now, Ct).Returns([
            new KindSchedule(WorkKind.Crawl, Duration.FromHours(6), [
                Line(AlicePhotos, "/data/originals/alice", Alice, "alice", new ScheduleTime(null, ScheduleState.Due, null)),
            ]),
        ]);

        var result = await SetAsync("Crawl", 6);

        result.Result.Should().BeOfType<Ok<WorkScheduleDto>>()
            .Which.Value.Should().BeEquivalentTo(new WorkScheduleDto("Crawl", 6, [
                new WorkScheduleLineDto("alice", AlicePhotos, null, null, "Due", null, false),
            ]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(744)]
    [InlineData(-1)]
    public async Task SetIntervalAsync_HoursOutOfBounds_IsAValidationProblemAndSetsNothingAsync(int hours)
    {
        var result = await SetAsync("Crawl", hours);

        ProblemAssertions.AssertInvalidField(
            result.Result, "intervalHours", "invalid_schedule_interval", "intervalHours must be from 1 to 743.");
        await service.DidNotReceive().SetIntervalAsync(Arg.Any<WorkKind>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("crawl")]
    [InlineData("1")]
    [InlineData(" Crawl")]
    [InlineData("Crawl, TokenCleanup")]
    [InlineData("Nothing")]
    public async Task SetIntervalAsync_KindNotSpelledByName_IsNotFoundAsync(string kind)
    {
        var result = await SetAsync(kind, 6);

        result.Result.Should().BeOfType<NotFound>();
        await service.DidNotReceive().SetIntervalAsync(Arg.Any<WorkKind>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetIntervalAsync_KindWithoutASchedule_IsNotFoundAsync()
    {
        service.SetIntervalAsync(WorkKind.ProxySweep, 6, Ct).Returns(false);

        var result = await SetAsync("ProxySweep", 6);

        result.Result.Should().BeOfType<NotFound>();
        await schedules.DidNotReceive().ListAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetIntervalAsync_KindGoneFromTheReadBack_IsNotFoundAsync()
    {
        service.SetIntervalAsync(WorkKind.Crawl, 6, Ct).Returns(true);
        schedules.ListAsync(Now, Ct).Returns([new KindSchedule(WorkKind.TokenCleanup, Duration.FromHours(24), [])]);

        var result = await SetAsync("Crawl", 6);

        result.Result.Should().BeOfType<NotFound>();
    }
}
