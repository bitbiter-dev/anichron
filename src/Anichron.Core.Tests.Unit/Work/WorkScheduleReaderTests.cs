using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using NodaTime;
using NSubstitute;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkScheduleReaderTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 7, 12, 0);
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Alice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid MiraPhotos = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid AlicePhotos = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Running = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private static readonly EnabledConfigWithOwner AliceConfig = new(AlicePhotos, "/data/originals/alice", Alice, "alice");
    private static readonly EnabledConfigWithOwner MiraConfig = new(MiraPhotos, "/data/originals/mira", Mira, "mira");

    private readonly IWorkScheduleIntervalReader intervals = Substitute.For<IWorkScheduleIntervalReader>();
    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkItemReader items = Substitute.For<IWorkItemReader>();
    private readonly Dictionary<string, ScheduleRun> found = [];

    public WorkScheduleReaderTests()
    {
        configs.ListEnabledWithOwnersAsync(Arg.Any<CancellationToken>()).Returns([AliceConfig, MiraConfig]);
        items.ScheduleRunsAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<string>>()
                .ToDictionary(key => key, key => found.GetValueOrDefault(key, ScheduleRun.Never)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WorkScheduleReader Reader => new(intervals, configs, items, new ScheduleKeys());

    private Task<IReadOnlyList<KindSchedule>> ListAsync() => Reader.ListAsync(Now, Ct);

    private void Stored(params (WorkKind Kind, int Hours)[] stored)
        => intervals.ReadAsync(Arg.Any<CancellationToken>())
            .Returns(stored.ToDictionary(s => s.Kind, s => Duration.FromHours(s.Hours)));

    [Fact]
    public async Task ListAsync_ListsPerConfigKindsFirstThenTheOthersEachInKindOrderAsync()
    {
        Stored((WorkKind.WorkItemRetention, 24), (WorkKind.CompactPreview, 4), (WorkKind.TokenCleanup, 24),
            (WorkKind.Crawl, 6), (WorkKind.BurstDetection, 4));

        var kinds = await ListAsync();

        kinds.Select(k => (k.Kind, k.Interval)).Should().Equal(
            (WorkKind.Crawl, Duration.FromHours(6)),
            (WorkKind.BurstDetection, Duration.FromHours(4)),
            (WorkKind.CompactPreview, Duration.FromHours(4)),
            (WorkKind.TokenCleanup, Duration.FromHours(24)),
            (WorkKind.WorkItemRetention, Duration.FromHours(24)));
    }

    [Fact]
    public async Task ListAsync_PerConfigKind_HasALinePerActiveConfigTimedByItsKeyAsync()
    {
        Stored((WorkKind.Crawl, 4));
        found[$"crawl:{MiraPhotos}"] = new ScheduleRun(Now - Duration.FromHours(1), null);
        found[$"crawl:{AlicePhotos}"] = new ScheduleRun(Now - Duration.FromHours(5), Running);

        var crawl = (await ListAsync()).Should().ContainSingle().Which;

        crawl.Lines.Should().Equal(
            new ScheduleLine(AliceConfig, new ScheduleTime(Now - Duration.FromHours(1), ScheduleState.Active, Running)),
            new ScheduleLine(MiraConfig, new ScheduleTime(Now + Duration.FromHours(3), ScheduleState.Upcoming, null)));
    }

    [Fact]
    public async Task ListAsync_KindWithOneSchedule_HasOneLineWithoutAConfigAsync()
    {
        Stored((WorkKind.TokenCleanup, 24));
        found["token-cleanup"] = new ScheduleRun(Now - Duration.FromHours(30), null);

        var cleanup = (await ListAsync()).Should().ContainSingle().Which;

        cleanup.Lines.Should().Equal(
            new ScheduleLine(null, new ScheduleTime(Now - Duration.FromHours(6), ScheduleState.Due, null)));
    }

    [Fact]
    public async Task ListAsync_AsksForEveryKeyInOneReadAsync()
    {
        Stored((WorkKind.Crawl, 4), (WorkKind.TokenCleanup, 24));

        await ListAsync();

        await items.Received(1).ScheduleRunsAsync(
            Arg.Is<IReadOnlyCollection<string>>(keys => keys.SequenceEqual(new[] { $"crawl:{AlicePhotos}", $"crawl:{MiraPhotos}", "token-cleanup" })),
            Ct);
    }

    [Fact]
    public async Task OfAsync_PerConfigKind_TimesALinePerActiveConfigByTheIntervalGivenAsync()
    {
        found[$"crawl:{MiraPhotos}"] = new ScheduleRun(Now - Duration.FromHours(1), null);

        var crawl = await Reader.OfAsync(WorkKind.Crawl, Duration.FromHours(6), Now, Ct);

        crawl.Should().BeEquivalentTo(new KindSchedule(WorkKind.Crawl, Duration.FromHours(6), [
            new ScheduleLine(AliceConfig, new ScheduleTime(null, ScheduleState.Due, null)),
            new ScheduleLine(MiraConfig, new ScheduleTime(Now + Duration.FromHours(5), ScheduleState.Upcoming, null)),
        ]));
        await intervals.DidNotReceive().ReadAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OfAsync_KindWithOneSchedule_HasOneLineWithoutAConfigAsync()
    {
        found["token-cleanup"] = new ScheduleRun(Now - Duration.FromHours(30), null);

        var cleanup = await Reader.OfAsync(WorkKind.TokenCleanup, Duration.FromHours(48), Now, Ct);

        cleanup.Lines.Should().Equal(
            new ScheduleLine(null, new ScheduleTime(Now + Duration.FromHours(18), ScheduleState.Upcoming, null)));
    }
}
