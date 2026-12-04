using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Endpoints;

public sealed record ActiveConfigWithOwnerDto(Guid Id, string RootPath, string OwnerName);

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
        CancellationToken ct)
    {
        var list = await configs.ListActiveWithOwnersAsync(ct);
        return TypedResults.Ok(list.ConvertAll(c => new ActiveConfigWithOwnerDto(c.Id, c.RootPath, c.OwnerName)));
    }
}
