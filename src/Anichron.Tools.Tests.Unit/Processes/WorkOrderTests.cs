using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>How the work that started earlier gets through a queue before later work, its gaps between two steps included.</summary>
public sealed class WorkOrderTests : IAsyncDisposable
{
    private readonly QueueScene one = new(HeavyLock.Of(1));
    private readonly QueueScene two = new(HeavyLock.Of(2));

    private static DateTimeOffset Earlier => QueueScene.Work;

    private static DateTimeOffset Later => Earlier.AddHours(1);

    public async ValueTask DisposeAsync()
    {
        await one.DisposeAsync();
        await two.DisposeAsync();
    }

    private static string Expects(QueueScene scene, SceneRun run) => Path.Combine(scene.Folder, $"{run.Own}.expects");

    [Fact]
    public async Task ARunOfEarlierWork_GoesAheadOfALaterWorksRun_ThatSaysWhy()
    {
        var holder = await one.JoinAsync("holder");
        var tests = await one.JoinOfAsync("tests", Later);
        await one.AdvanceAsync(1);
        var sweep = await one.JoinOfAsync("sweep", Earlier, TurnKind.Sweep);

        one.Owners.Should().Equal(holder.Owner, sweep.Owner, tests.Owner);
        await one.AdvanceAsync(9);
        tests.Lines[^1].Should().Be($"waiting for the heavy lock, behind 2, held by process {holder.Own}: holder; work that started earlier goes first");
    }

    [Fact]
    public async Task ARunWithoutAPlace_CountsFromItsArrival()
    {
        var holder = await one.JoinAsync("holder");
        var after = await one.JoinOfAsync("after", one.Now.AddSeconds(6));
        await one.AdvanceAsync(5);
        var placeless = await one.JoinOfAsync("placeless", null);

        one.Owners.Should().Equal(holder.Owner, placeless.Owner, after.Owner);
        one.Directory.TurnOf(placeless.Owner)!.Since.Should().Be(one.Now);
    }

    [Fact]
    public async Task ALaterWorksSweep_StaysOutBetweenTwoSteps_AndTheNextStepPassesIt()
    {
        var run = await one.ExpectAsync(Earlier);
        var tests = await one.JoinOfAsync("tests", Earlier, stepOf: run);
        tests.Works.Should().BeTrue();
        await tests.FinishAsync();

        var later = await one.JoinOfAsync("later sweep", Later, TurnKind.Sweep);

        await one.AdvanceAsync(30);
        later.Works.Should().BeFalse();
        later.Lines.Should().Equal($"waiting for the heavy lock, behind 1, kept between two steps of process {run.Own} in {QueueScene.DirectoryOf(run.Owner)}");

        var sweep = await one.JoinOfAsync("sweep", Earlier, TurnKind.Sweep, run);
        sweep.Works.Should().BeTrue();
        one.Owners.Should().Equal(sweep.Owner, later.Owner);
        await one.AdvanceAsync(10);
        later.Works.Should().BeFalse();
        later.Lines[^1].Should().Be($"waiting for the heavy lock, behind 1, held by process {sweep.Own}: sweep; work that started earlier goes first");

        await sweep.FinishAsync();
        await run.FinishAsync(5);
        (await run.EndedAsync()).Should().Be(5);
        await one.AdvanceAsync(10);
        later.Works.Should().BeTrue();
        File.Exists(Expects(one, run)).Should().BeFalse();
    }

    [Fact]
    public async Task WithTwoSlots_OneIsKept_AndTheOtherIsFree()
    {
        var run = await two.ExpectAsync(Earlier);
        var free = await two.JoinOfAsync("later tests", Later);
        free.Works.Should().BeTrue();

        var later = await two.JoinOfAsync("later sweep", Later, TurnKind.Sweep);

        later.Works.Should().BeFalse();
        later.Lines.Should().Equal($"waiting for the heavy lock, behind 2, kept between two steps of process {run.Own} in {QueueScene.DirectoryOf(run.Owner)}");
        var step = await two.JoinOfAsync("sweep", Earlier, TurnKind.Sweep, run);
        step.Works.Should().BeTrue();
        two.Owners.Should().Equal(free.Owner, step.Owner, later.Owner);
        await free.FinishAsync();
        await two.AdvanceAsync(10);
        later.Works.Should().BeTrue("the run's one step holds the only slot it may keep");
    }

    [Fact]
    public async Task ARunThatDied_KeepsNoSlot_AndItsFileGoes()
    {
        var run = await one.ExpectAsync(Earlier);
        var later = await one.JoinOfAsync("later", Later);
        one.Running.Remove(run.Own);

        await one.AdvanceAsync(10);

        later.Works.Should().BeTrue();
        File.Exists(Expects(one, run)).Should().BeFalse();
    }

    [Fact]
    public async Task AFileOfAnExpectingRunThatCannotBeRead_KeepsNoSlot()
    {
        Directory.CreateDirectory(one.Folder);
        await File.WriteAllTextAsync(Path.Combine(one.Folder, "77.expects"), "{", TestContext.Current.CancellationToken);

        (await one.JoinOfAsync("later", Later)).Works.Should().BeTrue();
    }

    [Fact]
    public async Task ARunWithoutAPlace_IsNotKeptOutByItself()
    {
        var run = await one.ExpectAsync(null);
        await one.AdvanceAsync(1);

        (await one.JoinOfAsync("tests", null, stepOf: run)).Works.Should().BeTrue();
    }

    [Fact]
    public async Task AStepOfARunWithoutAPlace_CountsFromTheRunsArrival()
    {
        var run = await one.ExpectAsync(null);
        var arrived = one.Now;
        await one.AdvanceAsync(1);
        var other = await one.JoinOfAsync("other", one.Now);
        await one.AdvanceAsync(1);

        var step = await one.JoinOfAsync("step", null, stepOf: run);

        step.Works.Should().BeTrue();
        one.Owners.Should().Equal(step.Owner, other.Owner);
        one.Directory.TurnOf(step.Owner)!.Since.Should().Be(arrived);
    }

    [Fact]
    public async Task AStepOfARunFromAnOlderWorktree_KeepsItsOwnTime()
    {
        var run = await one.ExpectAsync(Earlier);
        one.Directory.Expect(new Turn(run.Owner, TurnKind.Short, Earlier, false));

        var step = await one.JoinOfAsync("step", Later, stepOf: run);

        one.Directory.TurnOf(step.Owner)!.Since.Should().Be(Later);
    }

    [Fact]
    public async Task AnEarlierWorksRun_TakesTheSlotALaterRunExpects()
    {
        await one.ExpectAsync(Later);

        (await one.JoinOfAsync("earlier sweep", Earlier, TurnKind.Sweep)).Works.Should().BeTrue();
    }

    [Fact]
    public async Task TwoRunsOfOneWork_EachKeepTheirOwnSlot()
    {
        var backend = await two.ExpectAsync(Earlier);
        var ui = await two.ExpectAsync(Earlier);
        (await two.JoinOfAsync("ui sweep", Earlier, TurnKind.Sweep, ui)).Works.Should().BeTrue();

        var later = await two.JoinOfAsync("later", Later);

        later.Works.Should().BeFalse();
        later.Lines.Should().ContainSingle().Which.Should().Contain($"between two steps of process {backend.Own} ");
    }

    [Fact]
    public async Task ALabelledRunBetweenSteps_KeepsItsSlotFromEarlierOrdinaryWork_OnceItsLabelIsRead()
    {
        var run = await one.ExpectAsync(Later, LabelReading.By("issue #5"));
        run.LabelReads.Should().Be(1);

        var earlier = await one.JoinOfAsync("earlier", Earlier);

        earlier.Works.Should().BeFalse();
        earlier.Lines[0].Should().EndWith("; with skips-queue ahead: 1");
        run.Label = LabelReading.Ordinary;
        await one.AdvanceAsync(59);
        earlier.Works.Should().BeFalse();
        await one.AdvanceAsync(11);
        run.LabelReads.Should().Be(2);
        earlier.Works.Should().BeTrue();
    }

    [Fact]
    public async Task TheNextStepOfALabelledRun_IsLabelledAsItJoins_SoAWaitingRunCannotStartBeforeIt()
    {
        var run = await one.ExpectAsync(Later, LabelReading.By("issue #5"));
        var earlier = await one.JoinOfAsync("earlier sweep", Earlier, TurnKind.Sweep);

        var step = await one.JoinOfAsync("step", Later, stepOf: run);

        step.Works.Should().BeTrue();
        step.LabelReads.Should().Be(0);
        one.Owners.Should().Equal(step.Owner, earlier.Owner);
    }

    [Fact]
    public async Task ALabelThatCannotBeRead_IsAskedForAgainAfterTenSeconds()
    {
        var run = await one.ExpectAsync(Earlier, LabelReading.Unread("offline"));
        await one.AdvanceAsync(9);
        run.LabelReads.Should().Be(1);

        await one.AdvanceAsync(1);

        run.LabelReads.Should().Be(2);
    }

    [Fact]
    public async Task ARunBehindOneThatStaysOut_NamesTheRunBetweenSteps()
    {
        var run = await one.ExpectAsync(Earlier);
        await one.JoinOfAsync("first", Later);

        var second = await one.JoinOfAsync("second", Later);

        second.Lines.Should().Equal($"waiting for the heavy lock, behind 2, kept between two steps of process {run.Own} in {QueueScene.DirectoryOf(run.Owner)}");
    }

    [Fact]
    public async Task ARunKeepsItsSlot_BeforeItsLabelIsRead()
    {
        var answer = new TaskCompletionSource<LabelReading>();
        await one.ExpectAsync(Earlier, answer: answer.Task);

        var later = await one.JoinOfAsync("later", Later);

        await QueueScene.StepAsync(() => answer.SetResult(LabelReading.Ordinary));
        later.Works.Should().BeFalse();
    }

    [Fact]
    public async Task ALabelReadAfterTheWorkEnded_KeepsNoSlot()
    {
        var answer = new TaskCompletionSource<LabelReading>();
        var run = await one.ExpectAsync(Earlier, answer: answer.Task);
        await run.FinishAsync();

        await QueueScene.StepAsync(() => answer.SetResult(LabelReading.Ordinary));

        await run.EndedAsync();
        File.Exists(Expects(one, run)).Should().BeFalse();
    }

    [Fact]
    public async Task BehindTheFirstTickets_ARunThatDoesNotSayItsWorksTime_IsPassedToo()
    {
        var first = one.JoinOlder();
        var second = one.JoinOlder();
        foreach (var older in new[] { first, second })
            one.Directory.Write(new Turn(older, TurnKind.Short, Later, false), "older");

        var earlier = await one.JoinOfAsync("earlier", Earlier);

        one.Owners.Should().Equal(first, earlier.Owner, second);
    }

    [Fact]
    public async Task ASignal_EndsTheRunBetweenSteps_AndItsFileGoes()
    {
        var run = await one.ExpectAsync(Earlier);

        await run.StopAsync();

        await FluentActions.Awaiting(run.EndedAsync).Should().ThrowAsync<OperationCanceledException>();
        File.Exists(Expects(one, run)).Should().BeFalse();
        await one.AdvanceAsync(120);
        run.LabelReads.Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AmongTheFirstTickets_OnlyARunThatSaysItsWorksTime_IsPassed(bool says)
    {
        var run = await one.ExpectAsync(Earlier);
        var waiting = one.JoinOlder();
        one.Directory.Write(new Turn(waiting, TurnKind.Short, Later, false) { Since = says ? Later : null }, "waiting");

        var step = await one.JoinOfAsync("step", Earlier, stepOf: run);

        step.Works.Should().Be(says);
        one.Owners.Should().Equal(says ? step.Owner : waiting, says ? waiting : step.Owner);
    }
}
