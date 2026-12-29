namespace Anichron.Tools.Processes;

/// <summary>A run in a queue, as others see it.</summary>
/// <param name="Command">Its command.</param>
/// <param name="Turn">What it said about itself, or <c>null</c> for a caller from an older worktree.</param>
/// <param name="Holds">Whether it holds the lock: it says so, or it says nothing and its place gives it a slot.</param>
internal sealed record QueuedRun(string Command, Turn? Turn, bool Holds);

/// <summary>Reads who holds a lock and who waits, without joining its queue or changing a ticket.</summary>
/// <param name="gitDirectory">The git directory of those who share the lock.</param>
/// <param name="processes">The machine's processes.</param>
/// <param name="clock">Every wait.</param>
internal sealed class QueueReader(string gitDirectory, IProcessTable processes, TimeProvider clock)
{
    /// <summary>The live runs in the queue of <paramref name="machineLock"/>, first to last.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<QueuedRun>> ReadAsync(MachineLock machineLock, CancellationToken ct)
    {
        var directory = new LockDirectory(LockQueue.LocksIn(gitDirectory), machineLock.Name);
        List<(Ticket Ticket, string Command, Turn? Turn)> runs;
        using (await directory.EnterAsync(clock, ct))
            runs = [.. directory.Tickets().Select(ticket => (ticket, directory.CommandOf(ticket.Owner), directory.TurnOf(ticket.Owner)))];

        var running = await processes.RunningAsync(runs.Select(run => run.Ticket.ProcessId), ct);
        return [.. runs
            .Where(run => running.GetValueOrDefault(run.Ticket.ProcessId) == run.Ticket.Owner)
            .Select((run, place) => new QueuedRun(run.Command, run.Turn, run.Turn?.Started ?? (place < machineLock.Slots)))];
    }
}
