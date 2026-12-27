using Anichron.Testing.Time;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.TestDoubles;
using System.Collections.Concurrent;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class PictureMemoryTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly ConcurrentDictionary<string, IDisposable> held = [];
    private readonly PictureMemory memory = PictureMemories.Of(100);

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private async Task ReserveAsync(string picture, long bytes, CancellationToken giveUp)
    {
        try
        {
            held[picture] = await memory.ReserveAsync(bytes, giveUp);
            timeline.Record(picture);
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == giveUp)
        {
            timeline.Record($"{picture} gave up");
        }
    }

    private async Task GrantedAtOnceAsync(string picture, long bytes)
    {
        var reservation = ReserveAsync(picture, bytes, CancellationToken.None);
        reservation.IsCompleted.Should().BeTrue($"{picture} fits and nobody waits");
        await reservation;
        await timeline.ExpectAsync(new Called(picture));
    }

    private void HasToWait(string picture, long bytes, CancellationTokenSource? giveUp = null)
        => ReserveAsync(picture, bytes, giveUp?.Token ?? CancellationToken.None).IsCompleted.Should().BeFalse($"{picture} has to wait");

    [Fact]
    public async Task ReserveAsync_PicturesThatFitTogether_AreAllGrantedAtOnceAsync()
    {
        await GrantedAtOnceAsync("first", 30);
        await GrantedAtOnceAsync("second", 30);
        await GrantedAtOnceAsync("third", 40);

        HasToWait("one more", 1);
    }

    [Fact]
    public async Task ReserveAsync_TooLittleFree_WaitsUntilEnoughIsReturnedAsync()
    {
        await GrantedAtOnceAsync("first", 60);
        await GrantedAtOnceAsync("second", 40);
        HasToWait("waiting", 70);

        held["second"].Dispose();
        held["first"].Dispose();

        await timeline.ExpectAsync(new Called("waiting"));
        await memory.ShouldHaveFreeAsync(30);
    }

    [Fact]
    public async Task ReserveAsync_TooLittleReturned_IsNotGrantedAsync()
    {
        using var giveUp = new CancellationTokenSource();
        await GrantedAtOnceAsync("first", 60);
        await GrantedAtOnceAsync("second", 40);
        HasToWait("waiting", 41, giveUp);

        held["second"].Dispose();
        await giveUp.CancelAsync();

        await timeline.ExpectAsync(new Called("waiting gave up"));
        await memory.ShouldHaveFreeAsync(40);
    }

    [Fact]
    public async Task ReserveAsync_LargePictureUnderASteadyStreamOfSmallOnes_IsNotOvertakenAsync()
    {
        string[] running = ["running 1", "running 2", "running 3"];
        foreach (var picture in running)
            await GrantedAtOnceAsync(picture, 30);
        HasToWait("large", 100);

        foreach (var picture in running)
        {
            HasToWait("small", 10);
            held[picture].Dispose();
        }

        await timeline.ExpectAsync(new Called("large"));
        held["large"].Dispose();
        await timeline.ExpectAsync(new Called("small"), new Called("small"), new Called("small"));
        await memory.ShouldHaveFreeAsync(70);
    }

    [Fact]
    public async Task ReserveAsync_SeveralWaiting_AreGrantedInTheOrderTheyAskedAsync()
    {
        await GrantedAtOnceAsync("first", 60);
        HasToWait("second", 100);
        HasToWait("third", 10);
        HasToWait("fourth", 95);

        held["first"].Dispose();
        await timeline.ExpectAsync(new Called("second"));
        held["second"].Dispose();
        await timeline.ExpectAsync(new Called("third"));
        held["third"].Dispose();

        await timeline.ExpectAsync(new Called("fourth"));
        await memory.ShouldHaveFreeAsync(5);
    }

    [Fact]
    public async Task ReserveAsync_SeveralWaitingThatFitTogether_AreGrantedTogetherAsync()
    {
        await GrantedAtOnceAsync("first", 100);
        HasToWait("waiting", 20);
        HasToWait("waiting", 30);

        held["first"].Dispose();

        await timeline.ExpectAsync(new Called("waiting"), new Called("waiting"));
        await memory.ShouldHaveFreeAsync(50);
    }

    [Fact]
    public async Task ReserveAsync_EstimateOverTheAllowance_IsGrantedAloneAsync()
    {
        await GrantedAtOnceAsync("small", 1);
        HasToWait("huge", 1_000_000);
        held["small"].Dispose();
        await timeline.ExpectAsync(new Called("huge"));
        HasToWait("next", 1);

        held["huge"].Dispose();

        await timeline.ExpectAsync(new Called("next"));
        await memory.ShouldHaveFreeAsync(99);
    }

    [Fact]
    public async Task ReserveAsync_HeadGivesUp_LetsTheNextInAsync()
    {
        using var giveUp = new CancellationTokenSource();
        await GrantedAtOnceAsync("first", 60);
        memory.ReserveAsync(50, giveUp.Token).IsCompleted.Should().BeFalse();
        HasToWait("next", 30);

        await giveUp.CancelAsync();

        await timeline.ExpectAsync(new Called("next"));
        await memory.ShouldHaveFreeAsync(10);
    }

    [Fact]
    public async Task ReserveAsync_LaterWaitGivesUp_TakesNothingAsync()
    {
        using var giveUp = new CancellationTokenSource();
        await GrantedAtOnceAsync("first", 100);
        HasToWait("head", 50);
        HasToWait("later", 40, giveUp);

        await giveUp.CancelAsync();
        await timeline.ExpectAsync(new Called("later gave up"));
        held["first"].Dispose();

        await timeline.ExpectAsync(new Called("head"));
        await memory.ShouldHaveFreeAsync(50);
    }

    [Fact]
    public async Task ReserveAsync_CancelledOnceGranted_KeepsTheReservationAsync()
    {
        using var stop = new CancellationTokenSource();
        var granted = memory.ReserveAsync(60, stop.Token);
        granted.IsCompleted.Should().BeTrue("it fits and nobody waits");
        var reservation = await granted;

        await stop.CancelAsync();

        await memory.ShouldHaveFreeAsync(40);
        reservation.Dispose();
        await memory.ShouldHaveFreeAsync(100);
    }

    [Fact]
    public async Task Dispose_Twice_ReturnsTheMemoryOnceAsync()
    {
        await GrantedAtOnceAsync("first", 50);
        await GrantedAtOnceAsync("second", 20);

        held["second"].Dispose();
        held["second"].Dispose();

        await memory.ShouldHaveFreeAsync(50);
    }

    [Fact]
    public async Task Dispose_WithAWaiter_DoesNotContinueItInsideTheDisposeAsync()
    {
        await GrantedAtOnceAsync("first", 100);
        int? disposing = null;

        var ranInside = await Task.Run(
            () =>
            {
                var waiter = memory.ReserveAsync(1, CancellationToken.None).ContinueWith(
                    _ => disposing == Environment.CurrentManagedThreadId,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                disposing = Environment.CurrentManagedThreadId;
                held["first"].Dispose();
                disposing = null;
                return waiter;
            },
            TestContext.Current.CancellationToken).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

        ranInside.Should().BeFalse();
    }
}
