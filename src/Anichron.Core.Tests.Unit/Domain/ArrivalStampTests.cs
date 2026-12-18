using Anichron.Core.Domain;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Domain;

public sealed class ArrivalStampTests
{
    [Fact]
    public void At_IsTheStampedInstant()
    {
        var at = Instant.FromUtc(2026, 12, 17, 8, 30);

        new ArrivalStamp(at).At.Should().Be(at);
    }
}
