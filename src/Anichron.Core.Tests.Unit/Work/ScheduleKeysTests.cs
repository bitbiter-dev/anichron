using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class ScheduleKeysTests
{
    private static readonly Guid Config = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly ScheduleKeys keys = new();

    [Theory]
    [InlineData(WorkKind.Crawl, true)]
    [InlineData(WorkKind.BurstDetection, true)]
    [InlineData(WorkKind.CompactPreview, true)]
    [InlineData(WorkKind.TokenCleanup, false)]
    [InlineData(WorkKind.WorkItemRetention, false)]
    public void IsPerConfig_HoldsForTheKindsWhosePayloadNamesAStorageConfig(WorkKind kind, bool perConfig)
        => keys.IsPerConfig(kind).Should().Be(perConfig);

    [Theory]
    [InlineData(WorkKind.Crawl, "crawl:11111111-1111-1111-1111-111111111111")]
    [InlineData(WorkKind.BurstDetection, "burst-detection:11111111-1111-1111-1111-111111111111")]
    [InlineData(WorkKind.CompactPreview, "compact-preview:11111111-1111-1111-1111-111111111111")]
    public void For_PerConfigKind_IsThePayloadsKeyForTheConfig(WorkKind kind, string key)
        => keys.For(kind, Config).Should().Be(key);

    [Theory]
    [InlineData(WorkKind.TokenCleanup, "token-cleanup")]
    [InlineData(WorkKind.WorkItemRetention, "work-item-retention")]
    public void For_KindWithOneSchedule_IsItsPayloadsKey(WorkKind kind, string key)
        => keys.For(kind).Should().Be(key);

    [Theory]
    [InlineData(WorkKind.ProxyDeletion)]
    [InlineData(WorkKind.AssetPurge)]
    public void For_KindWhosePayloadTakesArgumentsAndNoConfig_HasNoSingleKey(WorkKind kind)
    {
        var act = () => keys.For(kind);

        act.Should().Throw<KeyNotFoundException>();
    }
}
