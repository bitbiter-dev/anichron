namespace Anichron.Core.Domain;

public class WorkerPresence
{
    public required string Name { get; set; }

    /// <summary>The user whose storage configs the Worker serves, or null when it serves every user's.</summary>
    public Guid? UserId { get; set; }

    public Instant LastSeenAt { get; set; }

    /// <summary>The Worker counts as running until this instant.</summary>
    public Instant ExpiresAt { get; set; }

    /// <summary>The kind of the item the Worker stopped for, because it did not stop when cancelled; null otherwise.</summary>
    public WorkKind? AbandonedKind { get; set; }

    /// <summary>The username owning that item's storage config; null for an unscoped item.</summary>
    public string? AbandonedOwnerName { get; set; }

    /// <summary>The proxy disk's free bytes at the last beat, while it was short of space for this Worker; null otherwise.</summary>
    public long? ShortOfSpaceFreeBytes { get; set; }
}
