using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Endpoints.Admin;

internal static class WorkItemDtoMapper
{
    internal static WorkItemDto ToDto(WorkItemView view)
        => new(
            view.Id,
            view.Kind.ToString(),
            view.StorageConfigId,
            view.RequestedBy,
            view.RequestedByName,
            view.OwnerName,
            view.Status.ToString(),
            view.Attempt,
            view.Stalls,
            view.ClaimedBy,
            view.RequestedAt,
            view.StartedAt,
            view.FinishedAt,
            view.UpdatedAt,
            view.CancelRequestedAt,
            new WorkProgressDto(view.Progress.Done, view.Progress.Total),
            view is { Status: WorkItemStatus.Succeeded or WorkItemStatus.Cancelled, Result: { } result }
                ? WorkJson.DeserializeResult(view.Kind, result)
                : null,
            view.Status is WorkItemStatus.Cancelled,
            view.Status is WorkItemStatus.Failed or WorkItemStatus.Cancelled ? view.Error : null);
}
