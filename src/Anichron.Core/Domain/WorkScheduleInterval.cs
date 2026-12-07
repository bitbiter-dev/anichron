namespace Anichron.Core.Domain;

/// <summary>How often the scheduler enqueues one periodic kind, for every storage config alike.</summary>
public class WorkScheduleInterval
{
    public const int MinHours = 1;

    /// <summary>30 days and 23 hours.</summary>
    public const int MaxHours = 743;

    public WorkKind Kind { get; set; }

    public int IntervalHours { get; set; }
}
