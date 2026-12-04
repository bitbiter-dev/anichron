namespace Anichron.Core.Domain;

public class WorkerPresence
{
    public required string Name { get; set; }

    /// <summary>The user whose storage configs the Worker serves, or null when it serves every user's.</summary>
    public Guid? UserId { get; set; }

    public Instant StartedAt { get; set; }
    public Instant LastSeenAt { get; set; }

    /// <summary>The Worker counts as running until this instant.</summary>
    public Instant ExpiresAt { get; set; }
}
