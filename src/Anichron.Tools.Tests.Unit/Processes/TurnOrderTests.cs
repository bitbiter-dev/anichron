using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class TurnOrderTests
{
    private static DateTimeOffset Now => new(2026, 12, 27, 14, 30, 0, TimeSpan.Zero);

    private static DateTimeOffset Today => Now.AddHours(-5);

    /// <summary>A run of the work that started today.</summary>
    /// <param name="owner">Its process.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="minutesAgo">When it arrived.</param>
    /// <param name="labelled">Whether its work skips the queue.</param>
    private static Turn Run(string owner, TurnKind kind, double minutesAgo, bool labelled = false)
        => new(owner, kind, Now.AddMinutes(-minutesAgo), labelled) { Since = Today };

    private static IEnumerable<string> Sorted(params Turn[] waiting) => TurnOrder.Sort(waiting, Now).Select(turn => turn.Owner);

    [Fact]
    public void ShortRuns_GoBeforeSweeps_EachByArrival()
        => Sorted(Run("late sweep", TurnKind.Sweep, 13), Run("early sweep", TurnKind.Sweep, 14), Run("late", TurnKind.Short, 1), Run("early", TurnKind.Short, 2))
            .Should().Equal("early", "late", "early sweep", "late sweep");

    [Fact]
    public void ASweepThatHasWaitedFifteenMinutes_GoesBeforeShortRuns_HoweverLongTheyWaited()
        => Sorted(Run("short", TurnKind.Short, 20), Run("almost", TurnKind.Sweep, 14.99), Run("overdue", TurnKind.Sweep, 15), Run("longest", TurnKind.Sweep, 16))
            .Should().Equal("longest", "overdue", "short", "almost");

    [Fact]
    public void LabelledRuns_GoBeforeAllOthers_InTheSameOrderAmongThemselves()
        => Sorted(
                Run("overdue", TurnKind.Sweep, 60),
                Run("labelled sweep", TurnKind.Sweep, 5, labelled: true),
                Run("short", TurnKind.Short, 30),
                Run("late labelled", TurnKind.Short, 1, labelled: true),
                Run("labelled", TurnKind.Short, 2, labelled: true),
                Run("labelled overdue", TurnKind.Sweep, 15, labelled: true))
            .Should().Equal("labelled overdue", "labelled", "late labelled", "labelled sweep", "overdue", "short");

    [Fact]
    public void RunsOfWorkThatStartedEarlier_GoFirst_WhateverTheirKindAndArrival()
        => Sorted(
                Run("overdue", TurnKind.Sweep, 60),
                Run("short", TurnKind.Short, 30),
                Run("sweep of earlier work", TurnKind.Sweep, 1) with { Since = Today.AddSeconds(-1) },
                Run("labelled later work", TurnKind.Sweep, 1, labelled: true) with { Since = Today.AddHours(1) })
            .Should().Equal("labelled later work", "sweep of earlier work", "overdue", "short");

    [Fact]
    public void ARunThatSaysNoTime_CountsFromItsArrival()
        => Sorted(
                Run("after", TurnKind.Short, 9) with { Since = Now.AddMinutes(-9) },
                Run("older worktree", TurnKind.Sweep, 10) with { Since = null },
                Run("before", TurnKind.Short, 1) with { Since = Now.AddMinutes(-11) })
            .Should().Equal("before", "older worktree", "after");

    [Theory]
    [InlineData(true, 1, 60)]
    [InlineData(true, 14.5, 30)]
    [InlineData(true, 15, 60)]
    [InlineData(true, 20, 60)]
    [InlineData(false, 14.5, 60)]
    public void TheNextLook_IsThePoll_OrTheSweepsLimitWhenThatComesFirst(bool sweep, double minutesAgo, double seconds)
        => TurnOrder.NextLook(Run("run", sweep ? TurnKind.Sweep : TurnKind.Short, minutesAgo), TimeSpan.FromMinutes(1), Now).Should().Be(TimeSpan.FromSeconds(seconds));
}
