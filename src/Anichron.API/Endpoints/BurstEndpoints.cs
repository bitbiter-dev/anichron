using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Endpoints;

public static class BurstEndpoints
{
    public static IEndpointRouteBuilder MapBurstEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Bursts.Group).WithTags("Bursts").RequireUser();
        group.MapGet(ApiPaths.Bursts.Members, GetMembersAsync)
             .Produces<IReadOnlyList<AssetDto>>()
             .Produces(StatusCodes.Status404NotFound);
        return app;
    }

    internal static async Task<IResult> GetMembersAsync(
        Guid burstId,
        AccessToken caller,
        [FromServices] IAssetViewReader reader,
        CancellationToken ct)
    {
        var members = await reader.ReadAsync(caller.UserId, new BurstMembers(burstId), ct);
        return members.Count == 0
            ? Results.NotFound()
            : Results.Ok(Bursts.Members(burstId, members));
    }
}
