using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Endpoints;

/// <summary>An active storage config an admin may queue work for.</summary>
/// <param name="Id">The config.</param>
/// <param name="RootPath">Its root path.</param>
/// <param name="OwnerName">Its owner's username.</param>
/// <param name="Served">Whether a running Worker claims its items.</param>
public sealed record ActiveConfigWithOwnerDto(Guid Id, string RootPath, string OwnerName, bool Served);

public static class StorageConfigEndpoints
{
    public static IEndpointRouteBuilder MapStorageConfigEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.AdminStorageConfigs.Group).WithTags("Storage configs")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListActiveAsync)
             .Produces<List<ActiveConfigWithOwnerDto>>();
        return app;
    }

    internal static async Task<Ok<List<ActiveConfigWithOwnerDto>>> ListActiveAsync(
        [FromServices] IUserStorageConfigRepository configs,
        [FromServices] IWorkerPresenceReader workers,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var list = await configs.ListActiveWithOwnersAsync(ct);
        var coverage = await workers.CoverageAsync(clock.GetCurrentInstant(), ct);
        return TypedResults.Ok(list.ConvertAll(c =>
            new ActiveConfigWithOwnerDto(c.Id, c.RootPath, c.OwnerName, coverage.Serves(c.OwnerId))));
    }
}
