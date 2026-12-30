using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class LockQueueTests : IAsyncDisposable
{
    private readonly QueueScene heavy = new(HeavyLock.Of(2));
    private readonly QueueScene land = new(MachineLock.Land);

    public async ValueTask DisposeAsync()
    {
        await heavy.DisposeAsync();
        await land.DisposeAsync();
    }

    private static LabelReading Labelled => LabelReading.By("issue #5");

    private async Task<(SceneRun First, SceneRun Second)> HoldBothSlotsAsync()
        => (await heavy.JoinAsync("first"), await heavy.JoinAsync("second"));

    [Fact]
    public async Task ARunThatFindsASlot_StartsAtOnce_SaysNothingAndAsksNothing()
    {
        var run = await heavy.JoinAsync("tests");

        run.Works.Should().BeTrue();
        heavy.Owners.Should().Equal(run.Owner);
        heavy.Directory.CommandOf(run.Owner).Should().Be("tests");
        await run.FinishAsync(3);
        (await run.EndedAsync()).Should().Be(3);
        run.Lines.Should().BeEmpty();
        run.LabelReads.Should().Be(0);
        Directory.EnumerateFileSystemEntries(heavy.Folder).Should().BeEmpty();
    }

    [Fact]
    public async Task TheHeavyLock_HasTwoHolders_AndTheThirdRunWaitsForASlot()
    {
        var (first, _) = await HoldBothSlotsAsync();

        var third = await heavy.JoinAsync("third");

        third.Works.Should().BeFalse();
        third.Lines.Should().Equal($"waiting for the heavy lock, behind 2, held by process {first.Own}: first");
        await first.FinishAsync();
        third.Works.Should().BeFalse();
        await heavy.AdvanceAsync(9.9);
        third.Works.Should().BeFalse();
        await heavy.AdvanceAsync(0.1);
        third.Works.Should().BeTrue();
        third.Lines.Skip(1).Should().Equal("took the heavy lock");
    }

    [Fact]
    public async Task ARunThatCountsFewerSlots_TradesNoTicketWithAHolder_SoNoThirdRunStarts()
    {
        var (first, _) = await HoldBothSlotsAsync();
        var sweep = await heavy.JoinCountingAsync("sweep", 2, TurnKind.Sweep);
        await first.FinishAsync();
        await heavy.AdvanceAsync(10);
        sweep.Works.Should().BeTrue();

        var single = await heavy.JoinCountingAsync("single", 1);
        var last = await heavy.JoinAsync("last");

        heavy.Owners.TakeLast(3).Should().Equal(sweep.Owner, single.Owner, last.Owner);
        single.Works.Should().BeFalse();
        last.Works.Should().BeFalse();
        single.Lines.Should().ContainSingle().Which.Should().EndWith(": second");
    }

    [Fact]
    public async Task AWaitingRunWhoseCallerHasGone_LeavesTheQueue_AndNeverStarts()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var orphan = await heavy.JoinAsync("orphan");
        orphan.CallerGone = true;
        second.CallerGone = true;
        await first.FinishAsync();

        await heavy.AdvanceAsync(10);

        await FluentActions.Awaiting(orphan.EndedAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("the process that started this run has gone, so it leaves the queue");
        orphan.Works.Should().BeFalse();
        heavy.Owners.Should().Equal(second.Owner);
        second.Ended.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ARunWhoseWorkFails_LeavesTheQueue()
    {
        var run = await heavy.JoinAsync("tests");

        await run.FailAsync(new ToolStopException("no"));

        await FluentActions.Awaiting(run.EndedAsync).Should().ThrowAsync<ToolStopException>();
        Directory.EnumerateFileSystemEntries(heavy.Folder).Should().BeEmpty();
    }

    [Fact]
    public async Task ASignalWhileWaiting_LeavesTheQueueToTheOthers()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiting = await heavy.JoinAsync("waiting");

        await waiting.StopAsync();

        await FluentActions.Awaiting(waiting.EndedAsync).Should().ThrowAsync<OperationCanceledException>();
        waiting.Works.Should().BeFalse();
        heavy.Owners.Should().Equal(first.Owner, second.Owner);
        File.Exists(Path.Combine(heavy.Folder, $"{waiting.Own}.turn")).Should().BeFalse();
        File.Exists(Path.Combine(heavy.Folder, $"{first.Own}.turn")).Should().BeTrue();
    }

    [Fact]
    public async Task AShortRun_GoesAheadOfAWaitingSweep_AndEachSaysWhy()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep);
        await heavy.AdvanceAsync(1);
        var tests = await heavy.JoinAsync("tests");

        heavy.Owners.Should().Equal(first.Owner, second.Owner, tests.Owner, sweep.Owner);
        await heavy.AdvanceAsync(9);
        var limit = heavy.Now + TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(10);
        sweep.Lines.Should().Equal(
            $"waiting for the heavy lock, behind 2, held by process {first.Own}: first",
            $"waiting for the heavy lock, behind 3, held by process {first.Own}: first; short runs that went ahead: 1, none will from {limit:HH:mm}");
        await first.FinishAsync();
        await heavy.AdvanceAsync(10);
        tests.Works.Should().BeTrue();
        sweep.Works.Should().BeFalse();
        await second.FinishAsync();
        await heavy.AdvanceAsync(10);
        sweep.Works.Should().BeTrue();
    }

    [Fact]
    public async Task ASweepUnderASteadyStreamOfShortRuns_GetsTheFirstSlotThatFreesAfterItsLimit()
    {
        var holder = await heavy.JoinAsync("holder");
        var current = await heavy.JoinAsync("short 0");
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep);
        var next = await heavy.JoinAsync("short 1");
        var served = 0;
        for (var minute = 1; minute < 15; minute++)
        {
            await current.FinishAsync();
            await heavy.AdvanceAsync(30);
            next.Works.Should().BeTrue($"short run {minute} overtakes the sweep");
            sweep.Works.Should().BeFalse();
            (current, next) = (next, await heavy.JoinAsync($"short {minute + 1}"));
            await heavy.AdvanceAsync(30);
            served++;
        }

        await heavy.AdvanceAsync(60);
        heavy.Owners.Should().Equal(holder.Owner, current.Owner, sweep.Owner, next.Owner);
        await current.FinishAsync();
        await heavy.AdvanceAsync(10);

        served.Should().Be(14);
        holder.Works.Should().BeTrue();
        sweep.Works.Should().BeTrue();
        next.Works.Should().BeFalse();
        next.Lines.Should().Contain(line => line.EndsWith("; a sweep that has waited 15 minutes goes first", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASweep_LooksAtTheMomentItsLimitEnds()
    {
        await HoldBothSlotsAsync();
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep, TimeSpan.FromSeconds(400));
        var tests = await heavy.JoinAsync("tests", poll: TimeSpan.FromHours(1));
        await heavy.AdvanceAsync(899);
        heavy.Owners.Skip(2).Should().Equal(tests.Owner, sweep.Owner);

        await heavy.AdvanceAsync(1);

        heavy.Owners.Skip(2).Should().Equal(sweep.Owner, tests.Owner);
    }

    [Fact]
    public async Task TheLandLock_HasOneHolder_AndServesTheOthersAsTheyCame()
    {
        var first = await land.JoinAsync("first");
        var second = await land.JoinAsync("second");
        await land.AdvanceAsync(1);
        var third = await land.JoinAsync("third");

        land.Started.Should().Equal("first");
        await first.FinishAsync();
        await land.AdvanceAsync(10);
        land.Started.Should().Equal("first", "second");
        third.Works.Should().BeFalse();
        await second.FinishAsync();
        await land.AdvanceAsync(10);
        land.Started.Should().Equal("first", "second", "third");
    }

    [Fact]
    public async Task ALabelledLanding_TakesTheNextTurn_AndTheOneRunningKeepsIts()
    {
        var first = await land.JoinAsync("first");
        var second = await land.JoinAsync("second");
        await land.AdvanceAsync(1);
        var labelled = await land.JoinAsync("labelled");
        labelled.Label = Labelled;
        await land.AdvanceAsync(60);

        land.Owners.Should().Equal(first.Owner, labelled.Owner, second.Owner);
        first.Works.Should().BeTrue();
        labelled.Works.Should().BeFalse();
        await first.FinishAsync();
        await land.AdvanceAsync(10);
        labelled.Works.Should().BeTrue();
        second.Works.Should().BeFalse();
    }

    [Fact]
    public async Task ALabelledRun_GoesAheadOfASweepPastItsLimit()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep);
        await heavy.AdvanceAsync(901);
        var labelled = await heavy.JoinAsync("labelled", TurnKind.Sweep);
        labelled.Label = Labelled;
        await heavy.AdvanceAsync(70);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, labelled.Owner, sweep.Owner);
        labelled.Lines.Should().Equal(
            $"waiting for the heavy lock, behind 3, held by process {first.Own}: first",
            "goes first: issue #5 has the label skips-queue",
            $"waiting for the heavy lock, behind 2, held by process {first.Own}: first");
        sweep.Lines[^1].Should().Be($"waiting for the heavy lock, behind 3, held by process {first.Own}: first; with skips-queue ahead: 1");
    }

    [Fact]
    public async Task ALabel_IsReadAtTheFirstWait_ThenEveryMinute()
    {
        await HoldBothSlotsAsync();
        var run = await heavy.JoinAsync("run");

        run.LabelReads.Should().Be(1);
        await heavy.AdvanceAsync(59);
        run.LabelReads.Should().Be(1);
        await heavy.AdvanceAsync(1);
        run.LabelReads.Should().Be(2);
        run.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task ALabelReadAtTheFirstWait_MovesTheRunAtOnce()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiting = await heavy.JoinAsync("waiting");
        var run = await heavy.JoinLabelledAsync("run", Labelled);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, run.Owner, waiting.Owner);
    }

    [Fact]
    public async Task ALabelTakenAway_MovesTheRunBack_AndItSaysSo()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiting = await heavy.JoinAsync("waiting");
        await heavy.AdvanceAsync(1);
        var run = await heavy.JoinLabelledAsync("run", Labelled);
        run.Label = LabelReading.Ordinary;

        await heavy.AdvanceAsync(60);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, waiting.Owner, run.Owner);
        run.Lines[^2].Should().Be("counts as ordinary work: no issue or PR of it has the label skips-queue");
        run.Lines[^1].Should().Be($"waiting for the heavy lock, behind 3, held by process {first.Own}: first");
    }

    [Fact]
    public async Task ALabelThatCannotBeRead_IsAskedForAtEachLook_AndSaidOnce_AlsoForARunThatHadIt()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiting = await heavy.JoinAsync("waiting");
        await heavy.AdvanceAsync(1);
        var run = await heavy.JoinLabelledAsync("run", Labelled);
        run.Label = LabelReading.Unread("offline");
        await heavy.AdvanceAsync(60);
        run.LabelReads.Should().Be(2);
        heavy.Owners.Should().Equal(first.Owner, second.Owner, waiting.Owner, run.Owner);

        run.Label = LabelReading.Unread("still offline");
        await heavy.AdvanceAsync(20);

        run.LabelReads.Should().Be(4);
        run.Lines.Where(line => line.Contains("could not be read", StringComparison.Ordinal))
            .Should().Equal("counts as ordinary work: its label skips-queue could not be read: offline");
        run.Label = Labelled;
        await heavy.AdvanceAsync(10);
        heavy.Owners.Should().Equal(first.Owner, second.Owner, run.Owner, waiting.Owner);
    }

    [Fact]
    public async Task ALockLookedAtEverySecond_IsTakenWithinOne_AndGitHubIsAskedNoMoreOftenForIt()
    {
        await using var light = new QueueScene(new MachineLock("light", 1) { Poll = TimeSpan.FromSeconds(1) });
        var first = await light.JoinAsync("first");
        var run = await light.JoinLabelledAsync("run", LabelReading.Unread("offline"));
        await light.AdvanceAsync(9);
        run.LabelReads.Should().Be(1);
        await light.AdvanceAsync(1);
        run.LabelReads.Should().Be(2);

        await first.FinishAsync();
        await light.AdvanceAsync(0.9);
        run.Works.Should().BeFalse();
        await light.AdvanceAsync(0.1);

        run.Works.Should().BeTrue();
    }

    [Fact]
    public async Task ACallerFromAnOlderWorktree_KeepsItsPlace_AndIsCounted()
    {
        var first = await heavy.JoinAsync("first");
        var holder = heavy.JoinOlder();
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep);
        var waiting = heavy.JoinOlder();
        var run = await heavy.JoinLabelledAsync("run", Labelled);

        heavy.Owners.Should().Equal(first.Owner, holder, run.Owner, waiting, sweep.Owner);
        run.Works.Should().BeFalse();
    }

    [Fact]
    public async Task AFileThatSaysNothingReadable_CountsAsNone()
    {
        await HoldBothSlotsAsync();
        var broken = heavy.JoinOlder();
        await File.WriteAllTextAsync(Path.Combine(heavy.Folder, $"{Ticket.IdOf(broken)}.turn"), "{", TestContext.Current.CancellationToken);
        var other = heavy.JoinOlder();
        await File.WriteAllTextAsync(Path.Combine(heavy.Folder, $"{Ticket.IdOf(other)}.turn"), "null", TestContext.Current.CancellationToken);

        var run = await heavy.JoinLabelledAsync("run", Labelled);

        heavy.Owners.Skip(2).Should().Equal(broken, other, run.Owner);
    }

    [Fact]
    public async Task ATicketWhoseProcessHasGone_FreesItsSlot_WithItsFiles()
    {
        var first = await heavy.JoinAsync("first");
        var gone = heavy.JoinOlder();
        heavy.Directory.Write(new Turn(gone, TurnKind.Short, heavy.Now, false), "gone");
        heavy.Running.Remove(Ticket.IdOf(gone));

        var run = await heavy.JoinAsync("run");

        run.Works.Should().BeTrue();
        run.Lines.Should().Equal($"skipped process {Ticket.IdOf(gone)} in the heavy queue, which has exited");
        heavy.Owners.Should().Equal(first.Owner, run.Owner);
        Directory.EnumerateFiles(heavy.Folder, $"{Ticket.IdOf(gone)}.*").Should().BeEmpty();
    }

    [Fact]
    public async Task ATicketWhoseProcessIdNowIsAnothers_IsSkipped_AndTheOthersFilesStay()
    {
        var first = await heavy.JoinAsync("first");
        heavy.Directory.Take($"{first.Own}@earlier");

        var run = await heavy.JoinAsync("run");

        run.Works.Should().BeTrue();
        heavy.Owners.Should().Equal(first.Owner, run.Owner);
        heavy.Directory.CommandOf(first.Owner).Should().Be("first");
    }

    [Fact]
    public async Task ATicketThatNamesNoProcess_IsSkipped()
    {
        await heavy.JoinAsync("first");
        heavy.Directory.Take("nobody");

        var run = await heavy.JoinAsync("run");

        run.Works.Should().BeTrue();
        run.Lines.Should().Equal("skipped process nobody in the heavy queue, which has exited");
    }

    [Fact]
    public async Task ATradeCutOffHalfway_IsHealed_AndTheRunWithoutATicketKeepsItsArrival()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var early = await heavy.JoinAsync("early");
        await heavy.AdvanceAsync(1);
        var late = await heavy.JoinAsync("late");
        heavy.Directory.Give(heavy.Directory.Tickets()[2], late.Owner);
        heavy.Owners.Should().Equal(first.Owner, second.Owner, late.Owner, late.Owner);

        await heavy.AdvanceAsync(10);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, early.Owner, late.Owner);
        await first.FinishAsync();
        await second.FinishAsync();
        await heavy.AdvanceAsync(10);
        early.Works.Should().BeTrue();
        late.Works.Should().BeTrue();
    }

    [Fact]
    public async Task ALinkLeftByATradeCutOff_StopsNoLaterTrade()
    {
        await HoldBothSlotsAsync();
        File.CreateSymbolicLink(Path.Combine(Path.GetDirectoryName(heavy.Folder)!, "heavy.trade"), "77@gone");
        var sweep = await heavy.JoinAsync("sweep", TurnKind.Sweep);

        var tests = await heavy.JoinAsync("tests");

        heavy.Owners.Skip(2).Should().Equal(tests.Owner, sweep.Owner);
    }

    [Fact]
    public async Task ATicketNumberThatIsTaken_IsPassedOver()
    {
        Directory.CreateDirectory(Path.Combine(heavy.Folder, "0000000008"));
        await File.WriteAllTextAsync(Path.Combine(heavy.Folder, "0000000007"), "", TestContext.Current.CancellationToken);

        var run = await heavy.JoinAsync("run");

        run.Works.Should().BeTrue();
        heavy.Directory.Tickets().Should().Equal(new Ticket(9, run.Owner));
        new FileInfo(Path.Combine(heavy.Folder, "0000000009")).LinkTarget.Should().Be(run.Owner);
    }

    [Fact]
    public async Task ARun_JoinsAfterTheLastTicket_ThoughEarlierNumbersAreFree()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var last = heavy.JoinOlder();
        await second.FinishAsync();

        var run = await heavy.JoinAsync("run");

        heavy.Directory.Tickets().Should().Equal(new Ticket(1, first.Owner), new Ticket(3, last), new Ticket(4, run.Owner));
    }

    [Fact]
    public async Task AHolderThatNamesNoCommand_IsNamedByItsProcess()
    {
        var holder = heavy.JoinOlder();
        heavy.JoinOlder();

        var run = await heavy.JoinAsync("run");

        run.Lines.Should().Equal($"waiting for the heavy lock, behind 2, held by process {Ticket.IdOf(holder)}: ");
    }

    [Fact]
    public async Task ARun_WaitsWhileAnotherIsInTheQueuesCriticalSection()
    {
        SceneRun run;
        using (await heavy.Directory.EnterAsync(heavy.Clock, TestContext.Current.CancellationToken))
        {
            run = await heavy.JoinAsync("run");
            await heavy.AdvanceAsync(1);
            run.Works.Should().BeFalse();
        }

        await heavy.AdvanceAsync(0.05);

        run.Works.Should().BeTrue();
    }

    [Fact]
    public async Task AQueueThatCannotBeEntered_Fails()
    {
        Directory.CreateDirectory(heavy.Folder);
        var section = Path.Combine(Path.GetDirectoryName(heavy.Folder)!, "heavy.lock");
        File.CreateSymbolicLink(section, section);

        var run = await heavy.JoinAsync("run");

        run.Ended.IsFaulted.Should().BeTrue();
    }

    [Fact]
    public async Task AKilledWaiter_LosesItsPlaceToTheRunBehindIt()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiter = heavy.JoinOlder();
        var run = await heavy.JoinAsync("run");
        heavy.Running.Remove(Ticket.IdOf(waiter));

        await heavy.AdvanceAsync(10);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, run.Owner);
        run.Lines.Should().Equal(
            $"waiting for the heavy lock, behind 3, held by process {first.Own}: first",
            $"skipped process {Ticket.IdOf(waiter)} in the heavy queue, which has exited",
            $"waiting for the heavy lock, behind 2, held by process {first.Own}: first");
        await first.FinishAsync();
        await heavy.AdvanceAsync(10);
        run.Works.Should().BeTrue();
    }

    private SkipsQueueLabel Asking(Func<CancellationToken, Task<ProcessResult>> gh)
    {
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ScriptedRunner.Ok("floor-xcode-27\n"));
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call => gh(call.ArgAt<CancellationToken>(3)));
        return new SkipsQueueLabel(new GitCli(runner, "/repo", TextWriter.Null), new GhCli(runner, "/repo"), heavy.Clock);
    }

    private static string Answer(string pullRequests)
        => $$"""{"data":{"repository":{"issues":{"nodes":[]},"pullRequests":{"nodes":[{{pullRequests}}]} } } }""";

    [Fact]
    public async Task ALabelledPrOpenedWhileItsRunWaits_MovesTheRunAhead()
    {
        var (first, second) = await HoldBothSlotsAsync();
        var waiting = await heavy.JoinAsync("waiting");
        await heavy.AdvanceAsync(1);
        var answer = Answer("");
        var run = await heavy.JoinAskingAsync("run", Asking(_ => Task.FromResult(ScriptedRunner.Ok(answer))));
        heavy.Owners.Should().Equal(first.Owner, second.Owner, waiting.Owner, run.Owner);
        answer = Answer(/*lang=json,strict*/ """{"number":7,"isCrossRepository":false,"labels":{"nodes":[{"name":"skips-queue"}]},"closingIssuesReferences":{"nodes":[]}}""");

        await heavy.AdvanceAsync(60);

        heavy.Owners.Should().Equal(first.Owner, second.Owner, run.Owner, waiting.Owner);
        run.Lines.Should().ContainInOrder(
            "counts as ordinary work: its branch has no open PR and names no issue",
            "goes first: PR #7 has the label skips-queue");
    }

    [Fact]
    public async Task ACallThatNeverAnswers_HoldsAWaitingRunUpForTenSeconds()
    {
        var (first, _) = await HoldBothSlotsAsync();
        var run = await heavy.JoinAskingAsync(
            "run",
            Asking(ct =>
            {
                var never = new TaskCompletionSource<ProcessResult>();
                ct.Register(() => never.TrySetCanceled(ct));
                return never.Task;
            }));
        await first.FinishAsync();
        await heavy.AdvanceAsync(9);
        run.Works.Should().BeFalse();

        await heavy.AdvanceAsync(11);

        run.Works.Should().BeTrue();
        run.Lines.Should().Contain("counts as ordinary work: its label skips-queue could not be read: no answer within 10 seconds");
    }

    [Fact]
    public void ATicket_TakesTheLastOfAHundredNumbers_WhenTheOthersAreTaken()
    {
        TakeWithoutATicket(5, 99);

        heavy.Directory.Take("owner");

        heavy.Directory.Tickets().Should().Equal(new Ticket(104, "owner"));
    }

    [Fact]
    public void ATicket_IsGivenUp_WhenAHundredNumbersAreTaken()
    {
        TakeWithoutATicket(5, 100);

        var take = () => heavy.Directory.Take("owner");

        take.Should().Throw<ToolStopException>().WithMessage($"no ticket is free in {heavy.Folder}: tried 100 numbers from 5");
        heavy.Directory.Tickets().Should().BeEmpty();
    }

    /// <summary>Has numbers taken that no ticket shows, as when older callers take them after the queue was read.</summary>
    /// <param name="first">The first, after a file with the number before it.</param>
    /// <param name="count">How many.</param>
    private void TakeWithoutATicket(int first, int count)
    {
        Directory.CreateDirectory(heavy.Folder);
        File.WriteAllText(Path.Combine(heavy.Folder, $"{first - 1:D10}"), "");
        foreach (var number in Enumerable.Range(first, count))
            Directory.CreateDirectory(Path.Combine(heavy.Folder, $"{number:D10}"));
    }
}
