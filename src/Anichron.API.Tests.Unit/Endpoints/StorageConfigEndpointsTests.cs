using Anichron.API.Endpoints;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class StorageConfigEndpointsTests
{
    private static readonly Guid AdminId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ConfigId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid MiraId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid MiraConfigId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Instant Start = Instant.FromUtc(2026, 1, 1, 0, 0);

    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkerPresenceReader workers = Substitute.For<IWorkerPresenceReader>();
    private readonly IClock clock = Substitute.For<IClock>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ==========================================================================
    // ListActiveAsync
    // ==========================================================================

    private Task<Ok<List<EnabledConfigWithOwnerDto>>> ListActiveAsync()
        => StorageConfigEndpoints.ListActiveAsync(configs, workers, clock, Ct);

    [Fact]
    public async Task ListActiveAsync_ReturnsActiveConfigsAsDtosMarkingThoseARunningWorkerServesAsync()
    {
        clock.GetCurrentInstant().Returns(Start);
        configs.ListEnabledWithOwnersAsync(Ct).Returns([
            new(ConfigId, "/data/originals/alice", AdminId, "alice"),
            new(MiraConfigId, "/data/originals/mira", MiraId, "mira"),
        ]);
        workers.CoverageAsync(Start, Ct).Returns(new WorkerCoverage(false, new HashSet<Guid>([MiraId])));

        var result = await ListActiveAsync();

        result.Value.Should().Equal(
            new EnabledConfigWithOwnerDto(ConfigId, "/data/originals/alice", "alice", false),
            new EnabledConfigWithOwnerDto(MiraConfigId, "/data/originals/mira", "mira", true));
    }

    [Fact]
    public async Task ListActiveAsync_Empty_ReturnsEmptyListAsync()
    {
        configs.ListEnabledWithOwnersAsync(Ct).Returns([]);
        workers.CoverageAsync(Arg.Any<Instant>(), Ct).Returns(new WorkerCoverage(false, new HashSet<Guid>()));

        var result = await ListActiveAsync();

        result.Value.Should().BeEmpty();
    }
}
