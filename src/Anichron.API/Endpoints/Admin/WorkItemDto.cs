using Anichron.Core.Work;

namespace Anichron.API.Endpoints.Admin;

public sealed record WorkItemDto(
    Guid Id,
    string Kind,
    Guid? StorageConfigId,
    Guid? RequestedBy,
    string? RequestedByName,
    string? OwnerName,
    string Status,
    int Attempt,
    int Stalls,
    string? ClaimedBy,
    Instant RequestedAt,
    Instant? StartedAt,
    Instant? FinishedAt,
    Instant UpdatedAt,
    Instant? CancelRequestedAt,
    WorkProgressDto Progress,
    WorkResult? Result,
    bool ResultIsPartial,
    string? Error);

public sealed record WorkProgressDto(long Done, long? Total);

/// <summary>A page of one group of the work-item list, in that group's order.</summary>
/// <param name="Items">The page's items.</param>
/// <param name="Next">The <c>after</c> of the next page, or <c>null</c> on the last page.</param>
/// <param name="StreamFrom">The <c>Last-Event-ID</c> to follow the event stream from, so no change after this read is missed.</param>
public sealed record WorkItemPageDto(IReadOnlyList<WorkItemDto> Items, string? Next, string StreamFrom);

/// <summary>How many items each group of the work-item list holds.</summary>
/// <param name="Active">Queued and running items.</param>
/// <param name="Finished">Succeeded, failed and cancelled items.</param>
public sealed record WorkItemCountsDto(int Active, int Finished);
