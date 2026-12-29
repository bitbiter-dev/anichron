using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class WaitingLineTests
{
    private const string Place = "waiting for the heavy lock, behind 3, held by process 7: dotnet test";

    private static DateTimeOffset Noon => new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private static Turn Run(TurnKind kind, double minutes, bool labelled = false) => new("9@start", kind, Noon.AddMinutes(minutes), labelled) { Since = Noon };

    private static string Of(Turn own, params Turn?[] ahead) => Of(own, [], ahead);

    private static string Of(Turn own, Turn[] kept, Turn?[] ahead)
        => WaitingLine.Of(
            HeavyLock.Of(2),
            own,
            [.. ahead.Select((turn, index) => new RunAhead(7 + index, index == 0 ? "dotnet test" : "another", turn))],
            kept,
            TimeZoneInfo.CreateCustomTimeZone("reader", TimeSpan.FromHours(2), null, null));

    [Fact]
    public void ARunNobodyOvertook_SaysItsPlaceAndTheFirstHolder()
        => Of(Run(TurnKind.Short, 5), Run(TurnKind.Sweep, 1), null, Run(TurnKind.Short, 6)).Should().Be(Place);

    [Fact]
    public void ASweep_SaysHowManyShortRunsWentAhead_AndFromWhenNoneWill()
        => Of(Run(TurnKind.Sweep, 5), Run(TurnKind.Short, 6), Run(TurnKind.Short, 5), Run(TurnKind.Short, 7))
            .Should().Be($"{Place}; short runs that went ahead: 2, none will from 14:20");

    [Fact]
    public void AShortRunBehindALaterSweep_SaysWhy()
        => Of(Run(TurnKind.Short, 5), null, null, Run(TurnKind.Sweep, 6)).Should().Be($"{Place}; a sweep that has waited 15 minutes goes first");

    [Fact]
    public void AShortRunThatArrivedAfterTheSweepNowAheadOfIt_SaysWhy()
        => Of(Run(TurnKind.Short, 5), Run(TurnKind.Short, 1), null, Run(TurnKind.Sweep, 1)).Should().Be($"{Place}; a sweep that has waited 15 minutes goes first");

    [Fact]
    public void AShortRunBehindASweepThatHoldsAnotherSlot_WasNotOvertaken()
        => Of(Run(TurnKind.Short, 5), null, null, Run(TurnKind.Sweep, 1) with { Started = true }).Should().Be(Place);

    [Fact]
    public void ASweepBehindAnotherSweepOrALabelledOne_WasNotOvertaken()
    {
        Of(Run(TurnKind.Sweep, 5), null, null, Run(TurnKind.Sweep, 1)).Should().Be(Place);
        Of(Run(TurnKind.Short, 5), null, null, Run(TurnKind.Sweep, 1, labelled: true)).Should().Be($"{Place}; with skips-queue ahead: 1");
    }

    [Fact]
    public void LabelledRunsAhead_AreCounted_AndNotAsOvertakingShortRuns()
        => Of(Run(TurnKind.Sweep, 5), Run(TurnKind.Short, 6, labelled: true), Run(TurnKind.Sweep, 1, labelled: true), Run(TurnKind.Short, 8))
            .Should().Be($"{Place}; with skips-queue ahead: 2; short runs that went ahead: 1, none will from 14:20");

    [Fact]
    public void ALaterArrivalOfEarlierWork_SaysWhy_AndIsNotCountedByItsKind()
    {
        var earlier = Run(TurnKind.Short, 6) with { Since = Noon.AddHours(-1) };

        Of(Run(TurnKind.Sweep, 5), null, null, earlier).Should().Be($"{Place}; work that started earlier goes first");
        Of(Run(TurnKind.Sweep, 5), null, null, earlier with { Arrived = Noon }).Should().Be(Place);
        Of(Run(TurnKind.Sweep, 5), null, null, earlier with { Labelled = true }).Should().Be($"{Place}; with skips-queue ahead: 1");
        Of(Run(TurnKind.Sweep, 5), null, null, earlier with { Since = Noon.AddHours(1) }).Should().Be(Place);
    }

    [Fact]
    public void ASlotKeptBetweenSteps_NamesItsRun_UntilTheHoldersTakeEverySlot()
    {
        var kept = Run(TurnKind.Sweep, 1, labelled: true) with { Directory = "/repo/wt" };

        Of(Run(TurnKind.Short, 5), [kept], [null])
            .Should().Be("waiting for the heavy lock, behind 2, kept between two steps of process 9 in /repo/wt; with skips-queue ahead: 1");
        Of(Run(TurnKind.Short, 5), [kept], [null, null]).Should().Be($"{Place}; with skips-queue ahead: 1");
    }
}
