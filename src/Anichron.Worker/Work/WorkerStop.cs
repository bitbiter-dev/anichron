namespace Anichron.Worker.Work;

/// <summary>Why this Worker stops: the work item it gave up, when it gave one up.</summary>
public sealed class WorkerStop
{
    /// <summary>The item whose handler did not stop within the cancel grace, or null.</summary>
    public Guid? GivenUp { get; private set; }

    /// <summary>The process's exit code: non-zero once an item was given up.</summary>
    public int ExitCode => GivenUp is null ? 0 : 1;

    /// <summary>Records that this Worker gave up the item and stops for it.</summary>
    /// <param name="itemId">The item.</param>
    public void GiveUp(Guid itemId) => GivenUp = itemId;
}
