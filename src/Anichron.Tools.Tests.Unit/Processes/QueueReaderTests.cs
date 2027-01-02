using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class QueueReaderTests : IAsyncDisposable
{
    private readonly QueueScene heavy = new(HeavyLock.Of(1));

    public ValueTask DisposeAsync() => heavy.DisposeAsync();

    private async Task<IReadOnlyList<QueuedRun>> ReadAsync(int slots = 1)
    {
        using var reader = new SceneRun(heavy.NewProcess(), heavy.Running, () => { });
        return await new QueueReader(heavy.Common, reader, heavy.Clock).ReadAsync(HeavyLock.Of(slots), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AQueueNobodyEverJoined_IsEmpty() => (await ReadAsync()).Should().BeEmpty();

    [Fact]
    public async Task TheHolderAndTheWaitingRuns_AreRead_WithWhatTheySay()
    {
        var arrived = heavy.Now;
        var holder = await heavy.JoinAsync("holder");
        await heavy.AdvanceAsync(5);
        var waiting = await heavy.JoinLabelledAsync("waiting", LabelReading.By("issue #5"));
        await heavy.AdvanceAsync(10);

        var runs = await ReadAsync();

        runs.Should().Equal(
            new QueuedRun(
                "holder",
                new Turn(holder.Owner, TurnKind.Short, arrived, false) { Started = true, StartedAt = arrived, Directory = QueueScene.DirectoryOf(holder.Owner), Since = QueueScene.Work },
                true),
            new QueuedRun(
                "waiting",
                new Turn(waiting.Owner, TurnKind.Short, arrived.AddSeconds(5), true) { Directory = QueueScene.DirectoryOf(waiting.Owner), Since = QueueScene.Work },
                false));
    }

    [Fact]
    public async Task ARunThatWaited_SaysWhenItTookTheLock()
    {
        var holder = await heavy.JoinAsync("holder");
        await heavy.JoinAsync("waiting");
        await holder.FinishAsync();
        await heavy.AdvanceAsync(10);

        (await ReadAsync()).Should().ContainSingle().Which.Turn!.StartedAt.Should().Be(heavy.Now);
    }

    [Fact]
    public async Task ARunFromAnOlderWorktree_IsRead_AndHoldsAFreeSlot()
    {
        heavy.JoinOlder();
        heavy.JoinOlder();

        (await ReadAsync()).Should().Equal(new QueuedRun("", null, true), new QueuedRun("", null, false));
    }

    [Fact]
    public async Task ARunThatStarted_Holds_WhateverNumberOfSlotsIsCounted()
    {
        await heavy.JoinCountingAsync("first", 2);
        await heavy.JoinCountingAsync("second", 2);

        (await ReadAsync()).Select(run => run.Holds).Should().Equal(true, true);
    }

    [Fact]
    public async Task ARunAtTheFrontThatHasNotStarted_Waits()
    {
        var holder = await heavy.JoinAsync("holder");
        await heavy.JoinAsync("waiting");
        await holder.FinishAsync();

        (await ReadAsync()).Should().ContainSingle().Which.Holds.Should().BeFalse();
    }

    [Fact]
    public async Task ATicketWhoseProcessHasGone_IsLeftOut_AndStays()
    {
        var gone = heavy.JoinOlder();
        var next = heavy.JoinOlder();
        heavy.Running.Remove(Ticket.IdOf(gone));

        (await ReadAsync()).Should().Equal(new QueuedRun("", null, true));

        heavy.Owners.Should().Equal(gone, next);
    }

    [Fact]
    public async Task ARunBetweenTwoSteps_IsReadAfterTheHolders_WithoutATicket()
    {
        await heavy.JoinCountingAsync("holder", 2);
        var run = await heavy.ExpectAsync(QueueScene.Work);
        await heavy.JoinOfAsync("later", QueueScene.Work.AddHours(1));

        var runs = await ReadAsync();

        runs.Select(read => (read.Command, read.Holds, read.Kept)).Should().Equal(("holder", true, false), ("", false, true), ("later", false, false));
        runs[1].Turn!.Directory.Should().Be(QueueScene.DirectoryOf(run.Owner));
    }

    [Fact]
    public async Task RunsBetweenTwoSteps_AreReadInTheOrderTheyAreServed()
    {
        var third = await heavy.ExpectAsync(QueueScene.Work.AddHours(3));
        var first = await heavy.ExpectAsync(QueueScene.Work.AddHours(1));
        var second = await heavy.ExpectAsync(QueueScene.Work.AddHours(2));

        (await ReadAsync()).Select(read => read.Turn!.Owner).Should().Equal(first.Owner, second.Owner, third.Owner);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARunWhoseStepIsInTheQueue_IsReadOnlyAsThatStep(bool holds)
    {
        if (!holds)
            await heavy.JoinAsync("holder");
        var run = await heavy.ExpectAsync(QueueScene.Work);
        await heavy.JoinOfAsync("step", QueueScene.Work, TurnKind.Sweep, run);

        var runs = await ReadAsync();

        runs.Should().NotContain(read => read.Kept);
        runs[^1].Should().BeEquivalentTo(new { Command = "step", Holds = holds });
    }

    [Fact]
    public async Task ARunBetweenTwoStepsWhoseProcessHasGone_IsLeftOut()
    {
        var run = await heavy.ExpectAsync(QueueScene.Work);
        heavy.Running.Remove(run.Own);

        (await ReadAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AStep_IsReadWhileTheWorkRuns_AndGoesWithTheRun()
    {
        var turn = heavy.Turn();
        QueuedRun? seen = null;

        await turn(
            async (note, _) =>
            {
                await note("first step");
                await note("second step");
                seen = (await ReadAsync()).Should().ContainSingle().Which;
                return 0;
            },
            TestContext.Current.CancellationToken);

        seen!.Command.Should().Be("landing");
        seen.Turn.Should().BeEquivalentTo(new { Step = "second step", Started = true, StartedAt = heavy.Now });
        (await ReadAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AStepThatCannotBeWritten_IsSaid_AndTheWorkGoesOn()
    {
        var turn = heavy.Turn(out var run);

        var code = await turn(
            async (note, _) =>
            {
                var file = Path.Combine(heavy.Folder, $"{run.Own}.turn");
                File.Delete(file);
                Directory.CreateDirectory(file);
                await note("a step");
                Directory.Delete(file);
                return 3;
            },
            TestContext.Current.CancellationToken);

        code.Should().Be(3);
        run.Lines.Should().ContainSingle().Which.Should().StartWith("the heavy queue does not show the step \"a step\": ");
    }

    [Fact]
    public async Task AStep_WaitsFiveSecondsForTheQueue_AndTheWorkGoesOn()
    {
        var turn = heavy.Turn(out var run);
        var ended = Task.FromResult(0);

        await QueueScene.StepAsync(() => ended = turn(
            async (note, ct) =>
            {
                using var held = await heavy.Directory.EnterAsync(heavy.Clock, ct);
                await note("a step");
                return 3;
            },
            TestContext.Current.CancellationToken));

        await heavy.AdvanceAsync(4.9);
        ended.IsCompleted.Should().BeFalse();
        await heavy.AdvanceAsync(0.1);
        (await ended.WaitAsync(Timeline.DefaultSilenceLimit, CancellationToken.None)).Should().Be(3);
        run.Lines.Should().ContainSingle();
    }
}
