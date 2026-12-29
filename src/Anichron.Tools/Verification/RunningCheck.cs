namespace Anichron.Tools.Verification;

/// <summary>A check from the time it asks for its slot, and its times.</summary>
internal sealed class RunningCheck
{
    private readonly string name;
    private readonly Slot slot;
    private readonly TimeProvider clock;
    private readonly DateTimeOffset asked;
    private readonly long askedStamp;
    private readonly Task running;
    private long? started;
    private long ended;
    private int? exitCode;

    /// <summary>Initializes a new instance of the <see cref="RunningCheck"/> class and starts it.</summary>
    /// <param name="name">What the record calls it.</param>
    /// <param name="slot">What it waits for.</param>
    /// <param name="clock">Times it.</param>
    /// <param name="run">Waits for the slot and runs the check, calling <see cref="MarkStarted"/> in between; returns its exit code.</param>
    public RunningCheck(string name, Slot slot, TimeProvider clock, Func<RunningCheck, Task<int>> run)
    {
        (this.name, this.slot, this.clock) = (name, slot, clock);
        (asked, askedStamp) = (clock.GetUtcNow(), clock.GetTimestamp());
        running = RunAsync(run);
    }

    public bool HasEnded => running.IsCompleted;

    /// <summary>Waits until it has ended, and throws what ended it, if anything did but its command.</summary>
    public Task UntilEndedAsync() => running.WaitAsync(CancellationToken.None);

    /// <summary>Its command runs from now on, until <see cref="MarkWaiting"/> says otherwise.</summary>
    public void MarkStarted() => started ??= clock.GetTimestamp();

    /// <summary>It turned out to wait for its slot.</summary>
    public void MarkWaiting() => started = null;

    /// <summary>What the record says of it, once it has ended.</summary>
    public CheckRun Record()
        => new(name, slot, asked, Seconds(askedStamp, started ?? ended), Seconds(started ?? ended, ended), exitCode);

    private async Task RunAsync(Func<RunningCheck, Task<int>> run)
    {
        try
        {
            exitCode = await run(this);
        }
        finally
        {
            ended = clock.GetTimestamp();
        }
    }

    private double Seconds(long from, long to) => Math.Round(clock.GetElapsedTime(from, to).TotalSeconds, 1);
}
