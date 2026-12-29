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
                new Turn(holder.Owner, TurnKind.Short, arrived, false) { Started = true, StartedAt = arrived, Directory = QueueScene.DirectoryOf(holder.Owner) },
                true),
            new QueuedRun(
                "waiting",
                new Turn(waiting.Owner, TurnKind.Short, arrived.AddSeconds(5), true) { Directory = QueueScene.DirectoryOf(waiting.Owner) },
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
    public async Task ATicketWhoseProcessHasGone_IsLeftOut_AndStays()
    {
        var gone = heavy.JoinOlder();
        var next = heavy.JoinOlder();
        heavy.Running.Remove(Ticket.IdOf(gone));

        (await ReadAsync()).Should().Equal(new QueuedRun("", null, true));

        heavy.Owners.Should().Equal(gone, next);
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
}
