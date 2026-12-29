namespace Anichron.Tools.Processes;

/// <summary>
/// One run's wait in a queue. Each look, in the queue's critical section, removes the tickets of processes that have
/// gone, heals the run's own after a trade that a kill cut off, trades, and decides whether to start.
/// </summary>
/// <param name="machineLock">The lock.</param>
/// <param name="directory">Its queue.</param>
/// <param name="seams">What it runs against.</param>
/// <param name="poll">The time between looks.</param>
/// <param name="arrived">The run as it joins.</param>
/// <param name="command">Its command.</param>
internal sealed class QueueWait(MachineLock machineLock, LockDirectory directory, LockSeams seams, TimeSpan poll, Turn arrived, string command)
{
    private Turn own = arrived;
    private string? place;
    private string label = LabelReading.Ordinary.Says;
    private DateTimeOffset nextReading;

    /// <summary>Waits until the run starts, and returns it as it then stands in the queue.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<Turn> EndAsync(CancellationToken ct)
    {
        while (!await StartsAsync(ct))
        {
            var before = own;
            await ReadLabelWhenDueAsync(ct);
            if (own == before)
                await Task.Delay(TurnOrder.NextLook(own, poll, seams.Clock.GetUtcNow()), seams.Clock, ct);
        }

        if (place is not null)
            await SayAsync(WaitingLine.End(machineLock.Name));
        return own;
    }

    /// <summary>Whether the run starts now; otherwise says its place, when it changed.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">Nobody waits for the run any more.</exception>
    private async Task<bool> StartsAsync(CancellationToken ct)
    {
        if (seams.CallerGone())
            throw new ToolStopException("the process that started this run has gone, so it leaves the queue");
        if (await LookAsync(ct) is not { } line)
            return true;
        if (line != place)
            await SayAsync(line);
        place = line;
        return false;
    }

    /// <summary>Reads the label when it is time to, and says what changed.</summary>
    /// <param name="ct">A signal.</param>
    private async Task ReadLabelWhenDueAsync(CancellationToken ct)
    {
        if (seams.Clock.GetUtcNow() < nextReading)
            return;
        var reading = await seams.ReadLabel(ct);
        nextReading = seams.Clock.GetUtcNow() + (reading.Answered ? SkipsQueueLabel.Interval : poll);
        if (reading.Says != label)
            await SayAsync(reading.Says + reading.Reason);
        label = reading.Says;
        own = own with { Labelled = reading.Labelled };
    }

    /// <summary>Looks at the queue once: <c>null</c> when the run starts, otherwise the line that says its place.</summary>
    /// <param name="ct">A signal.</param>
    private async Task<string?> LookAsync(CancellationToken ct)
    {
        using var alone = await directory.EnterAsync(seams.Clock, ct);
        directory.Write(own, command);
        if (!directory.Tickets().Any(IsOwn))
            directory.Take(own.Owner);
        var (live, expecting) = await RemoveGoneAsync(ct);
        Trade(live);

        var ahead = directory.Tickets().TakeWhile(ticket => !IsOwn(ticket)).ToList();
        var kept = KeptAhead(live, expecting);
        if (ahead.Count + kept.Count < machineLock.Slots)
        {
            own = own with { Started = true, StartedAt = seams.Clock.GetUtcNow() };
            directory.Write(own, command);
            return null;
        }

        return WaitingLine.Of(
            machineLock,
            own,
            [.. ahead.Select(ticket => new RunAhead(ticket.ProcessId, directory.TurnOf(ticket.Owner)))],
            kept,
            ahead.Select(ticket => directory.CommandOf(ticket.Owner)).FirstOrDefault(""),
            seams.Clock.LocalTimeZone);
    }

    /// <summary>
    /// The expecting runs between two steps that go before this one: each keeps a slot. One whose step has a ticket, this
    /// run's own included, is counted by that ticket.
    /// </summary>
    /// <param name="live">The live tickets.</param>
    /// <param name="expecting">The live expecting runs.</param>
    private IReadOnlyList<Turn> KeptAhead(IEnumerable<Ticket> live, IEnumerable<Turn> expecting)
    {
        var inStep = live.Select(ticket => directory.TurnOf(ticket.Owner)?.StepOf).ToHashSet();
        var between = expecting.Where(run => !inStep.Contains(Ticket.IdOf(run.Owner)));
        return [.. TurnOrder.Sort([own, .. between], seams.Clock.GetUtcNow()).TakeWhile(run => run != own)];
    }

    /// <summary>
    /// Removes the tickets and expectations of processes that have gone and the run's own second ticket, and returns
    /// the rest.
    /// </summary>
    /// <param name="ct">A signal.</param>
    private async Task<(IReadOnlyList<Ticket> Tickets, IReadOnlyList<Turn> Expecting)> RemoveGoneAsync(CancellationToken ct)
    {
        var tickets = directory.Tickets();
        var expecting = directory.Expecting();
        var running = await seams.Processes.RunningAsync(
            [.. tickets.Select(ticket => ticket.ProcessId), .. expecting.Select(run => Ticket.IdOf(run.Owner))], ct);
        var live = new List<Ticket>();
        foreach (var ticket in tickets)
        {
            if (!Runs(ticket.Owner))
                await SkipAsync(ticket, running.ContainsKey(ticket.ProcessId));
            else if (IsOwn(ticket) && live.Exists(IsOwn))
                directory.Remove(ticket);
            else
                live.Add(ticket);
        }

        foreach (var gone in expecting.Where(run => !Runs(run.Owner)))
            directory.EndExpecting(gone.Owner);
        return (live, [.. expecting.Where(run => Runs(run.Owner))]);

        bool Runs(string owner) => running.GetValueOrDefault(Ticket.IdOf(owner)) == owner;
    }

    /// <summary>Removes the ticket of a process that has gone.</summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="reused">Whether another process has its id, and with it the files named after it.</param>
    private Task SkipAsync(Ticket ticket, bool reused)
    {
        directory.Remove(ticket);
        if (!reused)
            directory.Forget(ticket.Owner);
        return SayAsync($"skipped process {ticket.Owner.Split('@')[0]} in the {machineLock.Name} queue, which has exited");
    }

    /// <summary>
    /// Gives the tickets of those of <paramref name="live"/> that say they wait to the same runs, in their order. Among
    /// the first ones, as many as there are slots, only a run that says its work's time is known to wait when it says so.
    /// </summary>
    /// <param name="live">The live tickets.</param>
    private void Trade(IReadOnlyList<Ticket> live)
    {
        var traded = live
            .Select((ticket, place) => (Ticket: ticket, Turn: directory.TurnOf(ticket.Owner), First: place < machineLock.Slots))
            .Where(run => run.Turn is { Started: false } turn && (!run.First || turn.Since is not null))
            .ToList();
        var order = TurnOrder.Sort(traded.Select(run => run.Turn!), seams.Clock.GetUtcNow());
        foreach (var ((ticket, _, _), turn) in traded.Zip(order).Where(pair => pair.First.Ticket.Owner != pair.Second.Owner))
            directory.Give(ticket, turn.Owner);
    }

    private Task SayAsync(string line) => seams.Say.WriteLineAsync(line);

    private bool IsOwn(Ticket ticket) => ticket.Owner == own.Owner;
}
