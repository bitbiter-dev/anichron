using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>A lock every worktree of the repository on this machine shares.</summary>
/// <param name="Name">Its name, as <c>scripts/with-lock.sh</c> takes it.</param>
/// <param name="Slots">How many runs hold it at once.</param>
internal sealed record MachineLock(string Name, int Slots)
{
    /// <summary>One landing at a time (<c>scripts/land.sh</c>).</summary>
    public static MachineLock Land => new("land", 1);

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
internal sealed record LockSeams(IProcessTable Processes, Func<CancellationToken, Task<LabelReading>> ReadLabel, TimeProvider Clock, TextWriter Say);

/// <summary>
/// Runs work once it has <paramref name="machineLock"/>, in the order of <see cref="TurnOrder"/>.
/// </summary>
/// <remarks>
/// A run takes the next ticket and starts once fewer live tickets than the lock has slots come before its own, the rule
/// of <c>scripts/with-lock.sh</c>. To go ahead, waiting runs trade the owners of their tickets: a trade never adds,
/// removes or renumbers a ticket, and leaves alone the first live ones, as many as there are slots, and those of
/// callers from older worktrees, which say nothing about themselves.
/// </remarks>
/// <param name="machineLock">The lock.</param>
/// <param name="commonDirectory">The git directory every worktree shares.</param>
/// <param name="seams">What it runs against.</param>
internal sealed class LockQueue(MachineLock machineLock, string commonDirectory, LockSeams seams)
{
    private readonly LockDirectory directory = new(LocksIn(commonDirectory), machineLock.Name);

    /// <summary>The time between a waiting run's looks.</summary>
    public TimeSpan Poll { get; init; } = TimeSpan.FromSeconds(10);

    public static string LocksIn(string commonDirectory) => Path.Combine(commonDirectory, "anichron-locks");

    /// <summary>The queue of <paramref name="machineLock"/> for the checkout the tool was started in.</summary>
    /// <param name="machineLock">The lock.</param>
    /// <param name="seams">What the tool runs against.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<LockQueue> OpenAsync(MachineLock machineLock, ToolSeams seams, CancellationToken ct)
    {
        var git = new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log);
        var label = new SkipsQueueLabel(git, new GhCli(seams.Runner, seams.WorkingDirectory), seams.Clock);
        return new LockQueue(
            machineLock, await git.CommonDirectoryAsync(ct), new LockSeams(new ProcessTable(seams.Runner), label.ReadAsync, seams.Clock, seams.Say));
    }

    /// <summary>Waits for a turn, runs <paramref name="work"/>, and leaves the queue once it has ended.</summary>
    /// <param name="kind">How long the work takes.</param>
    /// <param name="command">What others waiting read it as.</param>
    /// <param name="work">The work.</param>
    /// <param name="ct">A signal; it ends the wait, and the work as the work takes it.</param>
    public async Task<int> RunAsync(TurnKind kind, string command, Func<CancellationToken, Task<int>> work, CancellationToken ct)
    {
        var own = (await seams.Processes.RunningAsync([], ct))[seams.Processes.Own];
        try
        {
            await new QueueWait(machineLock, directory, seams, Poll, new Turn(own, kind, seams.Clock.GetUtcNow(), false), command).EndAsync(ct);
            return await work(ct);
        }
        finally
        {
            using var alone = await directory.EnterAsync(seams.Clock, CancellationToken.None);
            foreach (var ticket in directory.Tickets().Where(ticket => ticket.Owner == own))
                directory.Remove(ticket);
            directory.Forget(own);
        }
    }
}
