using Anichron.API.Infrastructure;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Endpoints;

/// <summary>A Worker as the admin sees it.</summary>
/// <param name="Name">The name it claims items under.</param>
/// <param name="Running">Whether its last beat has not expired.</param>
/// <param name="StartedAt">When its process started.</param>
/// <param name="LastSeenAt">Its last beat, or its graceful stop.</param>
/// <param name="ServedUser">The username whose configs it serves, or null for every user's.</param>
public sealed record WorkerDto(string Name, bool Running, Instant StartedAt, Instant LastSeenAt, string? ServedUser);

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
            new WorkerDto(w.Name, w.Running, w.StartedAt, w.LastSeenAt, w.ServedUser)).ToList());
    }
}
