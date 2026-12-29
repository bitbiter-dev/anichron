using Anichron.Testing.Time;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>
/// The queue of one lock in a scratch directory, and runs that wait in it on one clock. Everything a run awaits is
/// faked and each step is taken on a thread with no synchronization context, so once a step returns, every run has
/// done all it does until the clock moves again.
/// </summary>
/// <param name="machineLock">The lock.</param>
internal sealed class QueueScene(MachineLock machineLock) : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly ScratchDirectory common = new(Path.GetTempPath(), "queue-");
    private readonly List<SceneRun> runs = [];
    private int lastProcess = 100;

    /// <summary>When the work of every run began that a test gives no other time.</summary>
    public static DateTimeOffset Work => new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The processes that run, by id.</summary>
    public Dictionary<int, string> Running { get; } = [];

    /// <summary>The names of the runs whose work has started, in order.</summary>
    public List<string> Started { get; } = [];

    /// <summary>The common git directory.</summary>
    public string Common => common.Path;

    public LockDirectory Directory => new(LockQueue.LocksIn(common.Path), machineLock.Name);

    public string Folder => Path.Combine(LockQueue.LocksIn(common.Path), $"{machineLock.Name}.queue");

    public DateTimeOffset Now => timeline.Clock.GetUtcNow();

    public TimeProvider Clock => timeline.Clock;

    /// <summary>The owners of the tickets, first to last.</summary>
    public IReadOnlyList<string> Owners => [.. Directory.Tickets().Select(ticket => ticket.Owner)];

    /// <summary>Moves the clock on, a second at a time, so that a wait armed on the way ends on the way too.</summary>
    /// <param name="seconds">How far.</param>
    public Task AdvanceAsync(double seconds)
        => StepAsync(() =>
        {
            for (var left = TimeSpan.FromSeconds(seconds); left > TimeSpan.Zero; left -= TimeSpan.FromSeconds(1))
                timeline.Clock.Advance(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1));
        });

    /// <summary>Names a new process, which runs.</summary>
    public string NewProcess()
    {
        var id = ++lastProcess;
        return Running[id] = $"{id}@start";
    }

    /// <summary>Has a run join the queue.</summary>
    /// <param name="name">Its command.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="poll">The time between its looks, or <c>null</c> for the queue's own.</param>
    public Task<SceneRun> JoinAsync(string name, TurnKind kind = TurnKind.Short, TimeSpan? poll = null)
        => JoinAsync(name, kind, poll, LabelReading.Ordinary);

    /// <summary>Has a run join the queue that counts <paramref name="slots"/>, whatever the others count.</summary>
    /// <param name="name">Its command.</param>
    /// <param name="slots">How many runs it lets hold the lock.</param>
    /// <param name="kind">Its kind.</param>
    public Task<SceneRun> JoinCountingAsync(string name, int slots, TurnKind kind = TurnKind.Short)
        => JoinAsync(name, kind, null, LabelReading.Ordinary, null, slots);

    /// <summary>Has a short run join the queue.</summary>
    /// <param name="name">Its command.</param>
    /// <param name="label">What GitHub says of its label from the start.</param>
    public Task<SceneRun> JoinLabelledAsync(string name, LabelReading label) => JoinAsync(name, TurnKind.Short, null, label);

    /// <summary>Has a short run join the queue that asks GitHub about its label.</summary>
    /// <param name="name">Its command.</param>
    /// <param name="label">Asks.</param>
    public Task<SceneRun> JoinAskingAsync(string name, SkipsQueueLabel label) => JoinAsync(name, TurnKind.Short, null, LabelReading.Ordinary, label);

    /// <summary>Has a run of other work join the queue.</summary>
    /// <param name="name">Its command.</param>
    /// <param name="since">When its work began, or <c>null</c> without a place.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="stepOf">The run it is a step of, if any.</param>
    public Task<SceneRun> JoinOfAsync(string name, DateTimeOffset? since, TurnKind kind = TurnKind.Short, SceneRun? stepOf = null)
        => JoinAsync(new SceneRun(NewProcess(), Running, () => Started.Add(name)) { Since = since, StepOf = stepOf?.Own }, name, kind, null, null);

    /// <summary>Starts a run that will ask for the lock again and again, by steps of its own, until its work ends.</summary>
    /// <param name="since">When its work began, or <c>null</c> without a place.</param>
    /// <param name="label">What GitHub says of its label from the start.</param>
    /// <param name="answer">What it waits for instead, signal or not, if anything.</param>
    public async Task<SceneRun> ExpectAsync(DateTimeOffset? since, LabelReading? label = null, Task<LabelReading>? answer = null)
    {
        var run = new SceneRun(NewProcess(), Running, () => { }) { Since = since, Label = label ?? LabelReading.Ordinary, Answer = answer };
        runs.Add(run);
        await StepAsync(() => run.Ended = new LockQueue(machineLock, common.Path, SeamsOf(run)).ExpectAsync(run.WorkAsync, run.Signal));
        return run;
    }

    private Task<SceneRun> JoinAsync(string name, TurnKind kind, TimeSpan? poll, LabelReading label, SkipsQueueLabel? asks = null, int? slots = null)
        => JoinAsync(new SceneRun(NewProcess(), Running, () => Started.Add(name)) { Label = label, Asks = asks }, name, kind, poll, slots);

    private async Task<SceneRun> JoinAsync(SceneRun run, string name, TurnKind kind, TimeSpan? poll, int? slots)
    {
        runs.Add(run);
        var counted = machineLock with { Slots = slots ?? machineLock.Slots };
        var queue = poll is { } own ? new LockQueue(counted, common.Path, SeamsOf(run)) { Poll = own } : new LockQueue(counted, common.Path, SeamsOf(run));
        await StepAsync(() => run.Ended = queue.RunAsync(kind, name, run.WorkAsync, run.Signal));
        return run;
    }

    /// <summary>A landing's turn in this queue, as a process of its own.</summary>
    public InLandTurn Turn() => Turn(out _);

    /// <summary>A landing's turn in this queue, as <paramref name="run"/>.</summary>
    /// <param name="run">Its process.</param>
    public InLandTurn Turn(out SceneRun run)
    {
        var own = new SceneRun(NewProcess(), Running, () => { });
        runs.Add(own);
        run = own;
        return (work, ct) => new LockQueue(machineLock, common.Path, SeamsOf(own)).RunAsync(TurnKind.Short, "landing", work, ct);
    }

    /// <summary>Where a run was started.</summary>
    /// <param name="owner">Its process.</param>
    public static string DirectoryOf(string owner) => $"/repo/.claude/worktrees/{Ticket.IdOf(owner)}-work/src";

    private LockSeams SeamsOf(SceneRun run) => new(run, run.ReadLabelAsync, timeline.Clock, run.Said, () => run.CallerGone, DirectoryOf(run.Owner)) { Since = run.Since, StepOf = run.StepOf };

    /// <summary>Takes a ticket as a caller from an older worktree does, which says nothing about itself.</summary>
    public string JoinOlder()
    {
        System.IO.Directory.CreateDirectory(Folder);
        var owner = NewProcess();
        Directory.Take(owner);
        return owner;
    }

    public static Task StepAsync(Action step) => Task.Run(step);

    public async ValueTask DisposeAsync()
    {
        foreach (var run in runs)
        {
            await run.StopAsync();
            run.Dispose();
        }

        await timeline.DisposeAsync();
        common.Dispose();
    }
}

/// <summary>A run in a <see cref="QueueScene"/>, its work done when the test says so.</summary>
/// <param name="owner">Its process.</param>
/// <param name="running">The processes that run.</param>
/// <param name="started">Called when its work starts.</param>
internal sealed class SceneRun(string owner, IReadOnlyDictionary<int, string> running, Action started) : IProcessTable, IDisposable
{
    private readonly CancellationTokenSource signal = new();
    private readonly TaskCompletionSource<int> work = new();

    public string Owner => owner;

    public int Own => Ticket.IdOf(owner);

    public CancellationToken Signal => signal.Token;

    public StringWriter Said { get; } = new() { NewLine = "\n" };

    public IReadOnlyList<string> Lines => Said.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What GitHub says of its label.</summary>
    public LabelReading Label { get; set; } = LabelReading.Ordinary;

    /// <summary>What it asks instead of <see cref="Label"/>, if anything.</summary>
    public SkipsQueueLabel? Asks { get; init; }

    /// <summary>The answer it waits for instead of <see cref="Label"/>, if any.</summary>
    public Task<LabelReading>? Answer { get; init; }

    /// <summary>When its work began, or <c>null</c> without a place.</summary>
    public DateTimeOffset? Since { get; init; } = QueueScene.Work;

    /// <summary>The process of the run it is a step of, if any.</summary>
    public int? StepOf { get; init; }

    /// <summary>Whether whoever started it has gone.</summary>
    public bool CallerGone { get; set; }

    public int LabelReads { get; private set; }

    public bool Works { get; private set; }

    public Task<int> Ended { get; set; } = Task.FromResult(0);

    public Task<int> EndedAsync() => Ended.WaitAsync(Timeline.DefaultSilenceLimit, CancellationToken.None);

    public Task<LabelReading> ReadLabelAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        LabelReads++;
        return Answer ?? (Asks is null ? Task.FromResult(Label) : Asks.ReadAsync(ct));
    }

    public Task<IReadOnlyDictionary<int, string>> RunningAsync(IEnumerable<int> processIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<int, string>>(processIds.Append(Own).Distinct().Where(running.ContainsKey).ToDictionary(id => id, id => running[id]));

    public Task<int> WorkAsync(CancellationToken ct)
    {
        Works = true;
        started();
        return work.Task.WaitAsync(ct);
    }

    public Task FinishAsync(int exitCode = 0) => QueueScene.StepAsync(() => work.TrySetResult(exitCode));

    public Task FailAsync(Exception error) => QueueScene.StepAsync(() => work.TrySetException(error));

    /// <summary>Sends the run a signal, and returns once it has ended.</summary>
    public async Task StopAsync()
    {
        await signal.CancelAsync();
        await ((Task)EndedAsync()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    public void Dispose()
    {
        signal.Dispose();
        Said.Dispose();
    }
}
