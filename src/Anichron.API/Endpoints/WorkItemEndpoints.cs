using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json.Serialization;

namespace Anichron.API.Endpoints;

public sealed record QueueWorkRequest(
    [property: JsonConverter(typeof(NamedWorkKindConverter))] WorkKind Kind,
    Guid StorageConfigId);

public static class WorkItemEndpoints
{
    internal const int DefaultPageSize = 20;
    internal const int MaxPageSize = 200;

    public static IEndpointRouteBuilder MapWorkItemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.WorkItems.Group).WithTags("Work items")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListAsync);
        group.MapGet(ApiPaths.WorkItems.Events, StreamEvents);
        group.MapGet(ApiPaths.WorkItems.Counts, CountsAsync);
        group.MapGet(ApiPaths.WorkItems.ById, GetAsync);
        group.MapPost(string.Empty, QueueWorkAsync)
             .Produces<WorkItemDto>(StatusCodes.Status201Created)
             .Produces<WorkItemDto>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPost(ApiPaths.WorkItems.Cancel, CancelAsync);
        return app;
    }

    internal static async Task<Results<Created<WorkItemDto>, Ok<WorkItemDto>, ValidationProblem, NotFound, UnauthorizedHttpResult>> QueueWorkAsync(
        QueueWorkRequest request,
        ClaimsPrincipal caller,
        [FromServices] IWorkQueue queue,
        [FromServices] IWorkItemReader reader,
        [FromServices] QueueableWork queueable,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return TypedResults.Unauthorized();

        if (!queueable.Kinds.Contains(request.Kind))
            return ApiProblems.InvalidField(ErrorCodes.KindNotQueueable, "kind", $"{request.Kind} cannot be queued.");

        if (await queueable.EnqueueAsync(queue, request.Kind, request.StorageConfigId, callerId, ct) is not { } enqueued)
            return TypedResults.NotFound();

        var dto = WorkItemDtoMapper.ToDto((await reader.FindAsync(enqueued.Id, ct))!);
        return enqueued.Created
            ? TypedResults.Created(ApiPaths.WorkItems.ItemLocation(enqueued.Id), dto)
            : TypedResults.Ok(dto);
    }

    internal static async Task<Results<Ok<WorkItemPageDto>, ValidationProblem>> ListAsync(
        WorkItemGroup group,
        string? after,
        int? pageSize,
        [FromServices] IWorkItemReader reader,
        CancellationToken ct)
    {
        var size = pageSize ?? DefaultPageSize;
        if (size is < 1 or > MaxPageSize)
            return ApiProblems.InvalidField(ErrorCodes.InvalidPageSize, nameof(pageSize), $"pageSize must be from 1 to {MaxPageSize}.");
        KeysetCursor? cursor = null;
        if (after is not null && (cursor = KeysetCursors.Parse(after)) is null)
            return KeysetCursors.InvalidAfter();

        var streamFrom = await reader.LatestUpdateAsync(ct) ?? NodaConstants.UnixEpoch;
        var page = await reader.ListAsync(new WorkItemQuery(group, cursor, size), ct);
        return TypedResults.Ok(new WorkItemPageDto(
            [.. page.Items.Select(WorkItemDtoMapper.ToDto)],
            page.Next is { } next ? KeysetCursors.Format(next) : null,
            WorkItemEvents.FormatEventId(streamFrom)));
    }

    internal static async Task<Ok<WorkItemCountsDto>> CountsAsync(
        [FromServices] IWorkItemReader reader,
        CancellationToken ct)
    {
        var counts = await reader.CountsAsync(ct);
        return TypedResults.Ok(new WorkItemCountsDto(counts.Active, counts.Finished));
    }

    internal static async Task<Results<Ok<WorkItemDto>, NotFound>> GetAsync(
        Guid workItemId,
        [FromServices] IWorkItemReader reader,
        CancellationToken ct)
        => await reader.FindAsync(workItemId, ct) is { } item
            ? TypedResults.Ok(WorkItemDtoMapper.ToDto(item))
            : TypedResults.NotFound();

    /// <summary>
    /// Cancels a queued item at once (200), or asks the running item's Worker to cancel it at its
    /// next heartbeat (202). A finished item is a 409 showing the item as it is.
    /// </summary>
    /// <param name="workItemId">The item to cancel.</param>
    /// <param name="canceller">Makes the status-guarded cancel write.</param>
    /// <param name="reader">Reads the item after the cancel.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The item after the cancel, or 404 when there is none.</returns>
    internal static async Task<Results<Ok<WorkItemDto>, Accepted<WorkItemDto>, Conflict<WorkItemDto>, NotFound>> CancelAsync(
        Guid workItemId,
        [FromServices] IWorkItemCanceller canceller,
        [FromServices] IWorkItemReader reader,
        CancellationToken ct)
    {
        var outcome = await canceller.CancelAsync(workItemId, ct);
        if (outcome == CancelOutcome.NotFound || await reader.FindAsync(workItemId, ct) is not { } item)
            return TypedResults.NotFound();

        var dto = WorkItemDtoMapper.ToDto(item);
        return outcome switch
        {
            CancelOutcome.Cancelled => TypedResults.Ok(dto),
            CancelOutcome.Requested => TypedResults.Accepted(ApiPaths.WorkItems.ItemLocation(workItemId), dto),
            _ => TypedResults.Conflict(dto),
        };
    }

    internal static Results<ServerSentEventsResult<WorkItemDto>, UnauthorizedHttpResult> StreamEvents(
        [FromHeader(Name = "Last-Event-ID")] string? lastEventId,
        ClaimsPrincipal user,
        [FromServices] WorkItemEvents events,
        CancellationToken ct)
        => AccessToken.From(user) is { } token
            ? TypedResults.ServerSentEvents(events.StreamAsync(token, lastEventId, ct))
            : TypedResults.Unauthorized();
}
