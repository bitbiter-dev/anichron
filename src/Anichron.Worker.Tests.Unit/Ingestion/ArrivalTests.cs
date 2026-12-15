using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Ingestion;

public sealed class ArrivalTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 14, 9, 0);

    private static Arrival Build()
    {
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);
        return new Arrival(clock);
    }

    [Fact]
    public void Stamp_SetsTheRowsArrivalToNow()
    {
        var asset = new MediaAsset { ArrivedAt = Instant.FromUtc(2025, 1, 1, 0, 0) };

        Build().Stamp(asset);

        asset.ArrivedAt.Should().Be(Now);
    }

    [Fact]
    public void Now_IsTheClocksInstant() => Build().Now().Should().Be(Now);
}
