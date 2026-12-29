namespace Anichron.Tools.Processes;

/// <summary>A run in a queue, as others see it.</summary>
/// <param name="Command">Its command.</param>
/// <param name="Turn">What it said about itself, or <c>null</c> for a caller from an older worktree.</param>
/// <param name="Holds">Whether it holds the lock: it says so, or it says nothing and its place gives it a slot.</param>
internal sealed record QueuedRun(string Command, Turn? Turn, bool Holds)
{
    /// <summary>Whether it has no ticket but keeps a slot between two steps (<see cref="LockQueue.ExpectAsync"/>).</summary>
    public bool Kept { get; init; }
}

/// <summary>Reads who holds a lock and who waits, without joining its queue or changing a ticket.</summary>
/// <param name="gitDirectory">The git directory of those who share the lock.</param>
/// <param name="processes">The machine's processes.</param>
/// <param name="clock">Every wait.</param>
internal sealed class QueueReader(string gitDirectory, IProcessTable processes, TimeProvider clock)
{
    /// <summary>The live runs of <paramref name="machineLock"/>: those that hold it, those that keep a slot, then those that wait, each first to last.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<QueuedRun>> ReadAsync(MachineLock machineLock, CancellationToken ct)
    {
        var directory = new LockDirectory(LockQueue.LocksIn(gitDirectory), machineLock.Name);
        List<(Ticket Ticket, string Command, Turn? Turn)> tickets;
        IReadOnlyList<Turn> expecting;
        using (await directory.EnterAsync(clock, ct))
        {
            tickets = [.. directory.Tickets().Select(ticket => (ticket, directory.CommandOf(ticket.Owner), directory.TurnOf(ticket.Owner)))];
            expecting = directory.Expecting();
        }

        var running = await processes.RunningAsync(
            [.. tickets.Select(run => run.Ticket.ProcessId), .. expecting.Select(run => Ticket.IdOf(run.Owner))], ct);
        var runs = tickets
            .Where(run => Runs(run.Ticket.Owner))
            .Select((run, place) => new QueuedRun(run.Command, run.Turn, run.Turn?.Started ?? (place < machineLock.Slots)))
            .ToList();
        var kept = TurnOrder.BetweenSteps(runs.Select(run => run.Turn), expecting.Where(run => Runs(run.Owner)))
            .Select(run => new QueuedRun("", run, false) { Kept = true });
        return [.. runs.Where(run => run.Holds), .. kept, .. runs.Where(run => !run.Holds)];

        bool Runs(string owner) => running.GetValueOrDefault(Ticket.IdOf(owner)) == owner;
    }
}
