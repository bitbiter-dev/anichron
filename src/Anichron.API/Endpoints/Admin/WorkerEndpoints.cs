using Anichron.API.Infrastructure;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Endpoints.Admin;

/// <summary>A Worker as the admin sees it.</summary>
/// <param name="Name">The name it claims items under.</param>
/// <param name="Running">Whether its last beat has not expired.</param>
/// <param name="LastSeenAt">Its last beat, or its graceful stop.</param>
/// <param name="ServedUser">The username whose configs it serves, or null for every user's.</param>
/// <param name="Current">The running item it has claimed, or null when it runs none or is not running.</param>
/// <param name="Abandoned">The item it stopped for because the item did not stop when cancelled; null while it runs.</param>
/// <param name="ShortOfSpaceFreeBytes">
/// The proxy disk's free bytes while it is short of space for this Worker; null while there is enough or it is not running.
/// </param>
public sealed record WorkerDto(
    string Name,
    bool Running,
    Instant LastSeenAt,
    string? ServedUser,
    WorkerItemDto? Current,
    WorkerAbandonedDto? Abandoned,
    long? ShortOfSpaceFreeBytes);

/// <summary>The item a Worker is running.</summary>
/// <param name="Id">The item.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="OwnerName">The username owning its storage config, or null for maintenance.</param>
public sealed record WorkerItemDto(Guid Id, string Kind, string? OwnerName);

/// <summary>The item a Worker gave up and stopped for, as it was when the Worker stopped.</summary>
/// <param name="Kind">Its kind.</param>
/// <param name="OwnerName">The username owning its storage config, or null for an unscoped item.</param>
public sealed record WorkerAbandonedDto(string Kind, string? OwnerName);

public static class WorkerEndpoints
{
    public static IEndpointRouteBuilder MapWorkerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Workers.Group).WithTags("Workers")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListAsync)
             .Produces<List<WorkerDto>>();
        return app;
    }

    internal static async Task<Ok<List<WorkerDto>>> ListAsync(
        [FromServices] IWorkerPresenceReader workers,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var list = await workers.ListAsync(clock.GetCurrentInstant(), ct);
        return TypedResults.Ok(list.Select(w =>
            new WorkerDto(
                w.Name,
                w.Running,
                w.LastSeenAt,
                w.ServedUser,
                w.Current is { } item ? new WorkerItemDto(item.Id, item.Kind.ToString(), item.OwnerName) : null,
                w.Abandoned is { } abandoned ? new WorkerAbandonedDto(abandoned.Kind.ToString(), abandoned.OwnerName) : null,
                w.ShortOfSpaceFreeBytes))
            .ToList());
    }
}
