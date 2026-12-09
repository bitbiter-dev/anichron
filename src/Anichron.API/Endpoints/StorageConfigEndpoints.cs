using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Anichron.API.Endpoints;

/// <summary>A storage config as an admin manages it.</summary>
/// <param name="Id">The config.</param>
/// <param name="RootPath">Its root path.</param>
/// <param name="OwnerId">Its owner.</param>
/// <param name="OwnerName">Its owner's username.</param>
/// <param name="Served">Whether a running Worker claims its items.</param>
/// <param name="IsDisabled">Whether an admin disabled it.</param>
/// <param name="IsStopping">Whether it waits for its running item to end before a disable or removal completes.</param>
/// <param name="AssetCount">Every photo and video Anichron knows from it, missing and removed ones included.</param>
/// <param name="StoppingItemId">The running item it waits for, only while stopping.</param>
public sealed record StorageConfigDto(
    Guid Id,
    string RootPath,
    Guid OwnerId,
    string OwnerName,
    bool Served,
    bool IsDisabled,
    bool IsStopping,
    int AssetCount,
    Guid? StoppingItemId);

public sealed record AddStorageConfigRequest(Guid UserId, string RootPath);

public static class StorageConfigEndpoints
{
    public static IEndpointRouteBuilder MapStorageConfigEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.AdminStorageConfigs.Group).WithTags("Storage configs")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListAsync)
             .Produces<List<StorageConfigDto>>()
             .Produces(StatusCodes.Status404NotFound);
        group.MapPost(string.Empty, AddAsync)
             .Produces<StorageConfigDto>(StatusCodes.Status201Created)
             .Produces(StatusCodes.Status404NotFound)
             .ProducesValidationProblem(StatusCodes.Status409Conflict)
             .ProducesValidationProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost(ApiPaths.AdminStorageConfigs.Disable, DisableAsync)
             .Produces<StorageConfigDto>()
             .Produces(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost(ApiPaths.AdminStorageConfigs.Enable, EnableAsync)
             .Produces<StorageConfigDto>()
             .Produces(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete(ApiPaths.AdminStorageConfigs.ById, RemoveAsync)
             .Produces(StatusCodes.Status204NoContent)
             .Produces<StorageConfigDto>(StatusCodes.Status202Accepted)
             .Produces(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    /// <summary>Every storage config, or one user's.</summary>
    /// <param name="userId">Only this user's configs.</param>
    /// <param name="users">Tells an unknown user from one with no config.</param>
    /// <param name="rows">Reads the rows.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The configs by owner name and then path, or 404 when <paramref name="userId"/> names no user.</returns>
    internal static async Task<IResult> ListAsync(
        Guid? userId,
        [FromServices] IUserRepository users,
        [FromServices] StorageConfigRowReader rows,
        CancellationToken ct)
    {
        if (userId is { } id && await users.FindByIdAsync(id, ct) is null)
            return Results.NotFound();

        return Results.Ok(await rows.ListAsync(userId, ct));
    }

    internal static async Task<IResult> AddAsync(
        AddStorageConfigRequest request,
        ClaimsPrincipal caller,
        [FromServices] IAdminStorageConfigService service,
        [FromServices] IAdminResponseMapper mapper,
        [FromServices] StorageConfigRowReader rows,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        var result = await service.AddAsync(request.UserId, request.RootPath, callerId, ct);
        return await result.Match(
            config => RowAsync(rows, config.Id, row => Results.Created(ApiPaths.AdminStorageConfigs.ConfigLocation(row.Id), row), ct),
            error => Task.FromResult(mapper.GetAddStorageConfigProblem(error)));
    }

    internal static async Task<IResult> DisableAsync(
        Guid configId,
        [FromServices] IStorageConfigStopper stopper,
        [FromServices] StorageConfigRowReader rows,
        CancellationToken ct)
        => await stopper.StopAsync(configId, StopAction.Disable, ct) switch
        {
            StopOutcome.NotFound => Results.NotFound(),
            StopOutcome.Refused => Stopping(),
            _ => await RowAsync(rows, configId, Results.Ok, ct),
        };

    /// <summary>Enables a disabled config, and queues a crawl so it catches up.</summary>
    /// <param name="configId">The config.</param>
    /// <param name="caller">The admin, the crawl's requester.</param>
    /// <param name="stopper">Enables the config.</param>
    /// <param name="queue">Queues the crawl.</param>
    /// <param name="rows">Reads the config's row.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>200 with the row, 404, or 409 while the config is stopping.</returns>
    internal static async Task<IResult> EnableAsync(
        Guid configId,
        ClaimsPrincipal caller,
        [FromServices] IStorageConfigStopper stopper,
        [FromServices] IWorkQueue queue,
        [FromServices] StorageConfigRowReader rows,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        var outcome = await stopper.EnableAsync(configId, ct);
        if (outcome == EnableOutcome.Enabled)
            await queue.EnqueueAsync(CrawlPayload.For(configId), callerId, ct);
        return outcome switch
        {
            EnableOutcome.NotFound => Results.NotFound(),
            EnableOutcome.Refused => Stopping(),
            _ => await RowAsync(rows, configId, Results.Ok, ct),
        };
    }

    /// <summary>
    /// Removes a config with everything Anichron knew from it (204), or, while its work still runs, disables it at
    /// once and removes it when that work ends (202). Files in storage are never touched.
    /// </summary>
    /// <param name="configId">The config.</param>
    /// <param name="stopper">Stops the config.</param>
    /// <param name="rows">Reads the stopping config's row.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>
    /// 204, also when its work ended before the row was read; 202 with the row, 404, or 409 while a disable of it is
    /// stopping.
    /// </returns>
    internal static async Task<IResult> RemoveAsync(
        Guid configId,
        [FromServices] IStorageConfigStopper stopper,
        [FromServices] StorageConfigRowReader rows,
        CancellationToken ct)
        => await stopper.StopAsync(configId, StopAction.Remove, ct) switch
        {
            StopOutcome.Removed => Results.NoContent(),
            StopOutcome.NotFound => Results.NotFound(),
            StopOutcome.Refused => Stopping(),
            _ => await rows.FindAsync(configId, ct) is { } row ? Results.Accepted(null, row) : Results.NoContent(),
        };

    private static async Task<IResult> RowAsync(
        StorageConfigRowReader rows, Guid configId, Func<StorageConfigDto, IResult> found, CancellationToken ct)
        => await rows.FindAsync(configId, ct) is { } row ? found(row) : Results.NotFound();

    private static IResult Stopping()
        => ApiProblems.Problem(StatusCodes.Status409Conflict, ErrorCodes.StorageConfigStopping, ProblemMessages.StorageConfigStopping);
}
