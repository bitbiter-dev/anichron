using Anichron.Core.Work;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class ScheduleTimingTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 7, 12, 0);
    private static readonly Duration FourHours = Duration.FromHours(4);
    private static readonly Guid Item = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public void Of_NeverFinishedAndNothingActive_IsDueWithNoNextRun()
        => ScheduleTiming.Of(ScheduleRun.Never, FourHours, Now)
            .Should().Be(new ScheduleTime(null, ScheduleState.Due, null));

    [Fact]
    public void Of_FinishedLessThanAnIntervalAgo_IsUpcomingAtTheFinishPlusTheInterval()
        => ScheduleTiming.Of(new ScheduleRun(Instant.FromUtc(2026, 12, 7, 9, 30), null), FourHours, Now)
            .Should().Be(new ScheduleTime(Instant.FromUtc(2026, 12, 7, 13, 30), ScheduleState.Upcoming, null));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Of_FinishedAtLeastAnIntervalAgo_IsDue(int secondsEarlier)
    {
        var finished = Instant.FromUtc(2026, 12, 7, 8, 0) - Duration.FromSeconds(secondsEarlier);

        ScheduleTiming.Of(new ScheduleRun(finished, null), FourHours, Now)
            .Should().Be(new ScheduleTime(Instant.FromUtc(2026, 12, 7, 12, 0) - Duration.FromSeconds(secondsEarlier), ScheduleState.Due, null));
    }

    [Fact]
    public void Of_AnItemIsActive_IsActiveWithItsIdEvenWhenOverdue()
        => ScheduleTiming.Of(new ScheduleRun(Instant.FromUtc(2026, 12, 6, 0, 0), Item), FourHours, Now)
            .Should().Be(new ScheduleTime(Instant.FromUtc(2026, 12, 6, 4, 0), ScheduleState.Active, Item));

    [Fact]
    public void Of_AnItemIsActiveAndItNeverFinished_IsActiveWithNoNextRun()
        => ScheduleTiming.Of(new ScheduleRun(null, Item), FourHours, Now)
            .Should().Be(new ScheduleTime(null, ScheduleState.Active, Item));

    [Fact]
    public void Never_HasNoFinishAndNoActiveItem()
        => ScheduleRun.Never.Should().Be(new ScheduleRun(null, null));
}
