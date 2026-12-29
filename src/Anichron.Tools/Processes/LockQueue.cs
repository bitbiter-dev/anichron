using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>A lock the runs on this machine share, across every worktree or within one checkout.</summary>
/// <param name="Name">Its name, as <c>scripts/with-lock.sh</c> takes it.</param>
/// <param name="Slots">How many runs hold it at once.</param>
internal sealed record MachineLock(string Name, int Slots)
{
    /// <summary>The time between a waiting run's looks: how long a freed slot can stay empty.</summary>
    public TimeSpan Poll { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>One landing at a time (<c>scripts/land.sh</c>).</summary>
    public static MachineLock Land => new("land", 1);

    /// <summary>
    /// The slots of the clone's own mutation runner, none unless its git config sets some. The runner keeps their queue
    /// itself (<c>scripts/slots.sh</c>).
    /// </summary>
    /// <param name="git">Reads the setting.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The setting is no whole number of at least 1.</exception>
    public static Task<MachineLock> RemoteAsync(GitCli git, CancellationToken ct) => ConfiguredAsync(git, "remote", "anichron.remoteSlots", 0, ct);

    /// <summary>The lock <paramref name="name"/>, held by as many runs at once as the clone's git config sets.</summary>
    /// <param name="git">Reads the setting, which every worktree of the clone shares.</param>
    /// <param name="name">The lock.</param>
    /// <param name="setting">The setting's name.</param>
    /// <param name="unset">How many hold it in a clone without the setting.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The setting is no whole number of at least 1.</exception>
    public static async Task<MachineLock> ConfiguredAsync(GitCli git, string name, string setting, int unset, CancellationToken ct)
    {
        if (await git.SettingAsync(setting, ct) is not { } value)
            return new MachineLock(name, unset);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) && slots > 0
            ? new MachineLock(name, slots)
            : throw new ToolStopException($"{setting} in the git config is \"{value}\", not a whole number of at least 1");
    }
}

/// <summary>What a queue runs against.</summary>
/// <param name="Processes">The machine's processes.</param>
/// <param name="ReadLabel">Reads the run's label (<see cref="SkipsQueueLabel"/>).</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Say">Where a waiting run says its place.</param>
/// <param name="CallerGone">Whether whoever wanted the run has gone, so that a waiting one leaves the queue.</param>
/// <param name="Directory">Where the run was started, for whoever reads the queue.</param>
internal sealed record LockSeams(
    IProcessTable Processes, Func<CancellationToken, Task<LabelReading>> ReadLabel, TimeProvider Clock, TextWriter Say, Func<bool> CallerGone, string Directory)
{
    /// <summary>The run's <see cref="Turn.Since"/>, or <c>null</c> to count from its arrival.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>The run's <see cref="Turn.StepOf"/>.</summary>
    public int? StepOf { get; init; }
}

/// <summary>
/// Runs work once it has <paramref name="machineLock"/>, in the order of <see cref="TurnOrder"/>.
/// </summary>
/// <remarks>
/// A run takes the next ticket and starts once fewer live tickets than the lock has slots come before its own, the rule
/// of <c>scripts/with-lock.sh</c>. It also stays out for each run between two steps that goes before it
/// (<see cref="ExpectAsync"/>), which only delays a start. To go ahead, waiting runs trade the owners of their tickets:
/// a trade never adds, removes or renumbers a ticket, and leaves alone those of runs that say they have started, since
/// another run may count more slots, and those of callers from older worktrees that say nothing about themselves. Of the
/// first live ones, as many as there are slots, it trades only those of runs that say their work's time: only their
/// word that they wait is sure.
/// </remarks>
/// <param name="machineLock">The lock.</param>
/// <param name="gitDirectory">The git directory of those who share the lock: the common one, or a checkout's own.</param>
/// <param name="seams">What it runs against.</param>
internal sealed class LockQueue(MachineLock machineLock, string gitDirectory, LockSeams seams)
{
    private readonly LockDirectory directory = new(LocksIn(gitDirectory), machineLock.Name);

    private static TimeSpan NoteLimit => TimeSpan.FromSeconds(5);

    public static string LocksIn(string gitDirectory) => Path.Combine(gitDirectory, "anichron-locks");

    /// <summary>The queue of <paramref name="machineLock"/> for the checkout the tool was started in.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="seams">What the tool runs against.</param>
    /// <param name="callerGone">Whether whoever wanted the run has gone.</param>
    /// <param name="ct">A signal.</param>
    public static Task<LockQueue> OpenAsync(MachineLock machineLock, ToolSeams seams, Func<bool> callerGone, CancellationToken ct)
        => OpenAsync(machineLock, seams, callerGone, null, ct);

    /// <summary>As the other, for a step of a run that expects its turns (<see cref="ExpectAsync"/>).</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="seams">What the tool runs against.</param>
    /// <param name="callerGone">Whether whoever wanted the run has gone.</param>
    /// <param name="stepOf">The process id of that run.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<LockQueue> OpenAsync(MachineLock machineLock, ToolSeams seams, Func<bool> callerGone, int? stepOf, CancellationToken ct)
        => new(
            machineLock,
            await GitOf(seams).CommonDirectoryAsync(ct),
            SeamsOf(seams, callerGone) with { Since = await new WorkPlace(GitOf(seams), seams.Clock, seams.Say).SinceAsync(ct), StepOf = stepOf });

    /// <summary>The queue of the runs of one checkout, kept in its own git directory, which no other worktree shares.</summary>
    /// <param name="name">What the runs take turns at.</param>
    /// <param name="seams">What the tool runs against.</param>
    /// <param name="callerGone">Whether whoever wanted the run has gone.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<LockQueue> OpenInCheckoutAsync(string name, ToolSeams seams, Func<bool> callerGone, CancellationToken ct)
        => new(new MachineLock(name, 1), await GitOf(seams).DirectoryAsync(ct), SeamsOf(seams, callerGone));

    private static GitCli GitOf(ToolSeams seams) => new(seams.Runner, seams.WorkingDirectory, seams.Log);

    private static LockSeams SeamsOf(ToolSeams seams, Func<bool> callerGone)
        => new(
            new ProcessTable(seams.Runner),
            new SkipsQueueLabel(GitOf(seams), new GhCli(seams.Runner, seams.WorkingDirectory), seams.Clock).ReadAsync,
            seams.Clock,
            seams.Say,
            callerGone,
            seams.WorkingDirectory);

    /// <summary>Waits for a turn, runs <paramref name="work"/>, and leaves the queue once it has ended.</summary>
    /// <param name="kind">How long the work takes.</param>
    /// <param name="command">What others waiting read it as.</param>
    /// <param name="work">The work.</param>
    /// <param name="ct">A signal; it ends the wait, and the work as the work takes it.</param>
    public Task<int> RunAsync(TurnKind kind, string command, Func<CancellationToken, Task<int>> work, CancellationToken ct)
        => RunAsync(kind, command, (_, token) => work(token), ct);

    /// <summary>As <see cref="RunAsync(TurnKind, string, Func{CancellationToken, Task{int}}, CancellationToken)"/>, for work that says what it does as it goes.</summary>
    /// <param name="kind">How long the work takes.</param>
    /// <param name="command">What others waiting read it as.</param>
    /// <param name="work">The work.</param>
    /// <param name="ct">A signal; it ends the wait, and the work as the work takes it.</param>
    public async Task<int> RunAsync(TurnKind kind, string command, Func<NoteStep, CancellationToken, Task<int>> work, CancellationToken ct)
    {
        var own = (await seams.Processes.RunningAsync([], ct))[seams.Processes.Own];
        try
        {
            var turn = await new QueueWait(machineLock, directory, seams, Arriving(own, kind), command).EndAsync(ct);
            return await work(
                step => NoteAsync(turn with { Step = step }, command),
                ct);
        }
        finally
        {
            using var alone = await directory.EnterAsync(seams.Clock, CancellationToken.None);
            foreach (var ticket in directory.Tickets().Where(ticket => ticket.Owner == own))
                directory.Remove(ticket);
            directory.Forget(own);
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/>, whose steps ask for the lock one after another, each from a process this one starts
    /// (<see cref="Turn.StepOf"/>). Between two steps it keeps a slot from the runs it goes before.
    /// </summary>
    /// <param name="work">The work.</param>
    /// <param name="ct">A signal, for the work to take.</param>
    public async Task<int> ExpectAsync(Func<CancellationToken, Task<int>> work, CancellationToken ct)
    {
        var run = Arriving((await seams.Processes.RunningAsync([], ct))[seams.Processes.Own], TurnKind.Sweep);
        await SayExpectingAsync(run, ct);
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var label = FollowLabelAsync(run, ended.Token);
        try
        {
            return await work(ct);
        }
        finally
        {
            await ended.CancelAsync();
            await label.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            using var alone = await directory.EnterAsync(seams.Clock, CancellationToken.None);
            directory.EndExpecting(run.Owner);
        }
    }

    /// <summary>Reads the label of an expecting run again and again, as a waiting run does, and says when it changed.</summary>
    /// <param name="run">The run.</param>
    /// <param name="ct">Ends it.</param>
    private async Task FollowLabelAsync(Turn run, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var reading = await seams.ReadLabel(ct);
            run = run with { Labelled = reading.Labelled };
            await SayExpectingAsync(run, ct);
            await Task.Delay(reading.NextAfter, seams.Clock, ct);
        }
    }

    private async Task SayExpectingAsync(Turn run, CancellationToken ct)
    {
        using var alone = await directory.EnterAsync(seams.Clock, ct);
        directory.Expect(run);
    }

    /// <summary>A run as it comes to the queue.</summary>
    /// <param name="owner">Its process.</param>
    /// <param name="kind">Its kind.</param>
    private Turn Arriving(string owner, TurnKind kind)
    {
        var now = seams.Clock.GetUtcNow();
        return new Turn(owner, kind, now, false) { Directory = seams.Directory, Since = seams.Since ?? now, StepOf = seams.StepOf };
    }

    /// <summary>Writes what a run does now. A step that cannot be written within <see cref="NoteLimit"/> is only said: the work goes on.</summary>
    /// <param name="turn">The run, with its step.</param>
    /// <param name="command">Its command.</param>
    private async Task NoteAsync(Turn turn, string command)
    {
        using var limit = new CancellationTokenSource(NoteLimit, seams.Clock);
        try
        {
            using var alone = await directory.EnterAsync(seams.Clock, limit.Token);
            directory.Write(turn, command);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            await seams.Say.WriteLineAsync($"the {machineLock.Name} queue does not show the step \"{turn.Step}\": {e.Message}");
        }
    }
}
