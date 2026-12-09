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

/// <summary>Reads storage configs as rows of the list, with their Worker coverage and running items.</summary>
/// <param name="Configs">Reads the configs.</param>
/// <param name="Items">Reads each config's running item.</param>
/// <param name="Workers">Reads which owners a running Worker serves.</param>
/// <param name="Clock">Times the Worker coverage.</param>
public readonly record struct StorageConfigRows(
    [FromServices] IUserStorageConfigRepository Configs,
    [FromServices] IWorkItemReader Items,
    [FromServices] IWorkerPresenceReader Workers,
    [FromServices] IClock Clock)
{
    public async Task<List<StorageConfigDto>> ListAsync(Guid? ownerId, CancellationToken ct)
        => await RowsAsync(await Configs.ListWithOwnersAsync(ownerId, ct), ct);

    public async Task<StorageConfigDto?> FindAsync(Guid configId, CancellationToken ct)
        => await Configs.FindWithOwnerAsync(configId, ct) is { } config ? (await RowsAsync([config], ct))[0] : null;

    private async Task<List<StorageConfigDto>> RowsAsync(List<StorageConfigWithOwner> configs, CancellationToken ct)
    {
        var coverage = await Workers.CoverageAsync(Clock.GetCurrentInstant(), ct);
        var running = await Items.RunningByConfigAsync([.. configs.Select(c => c.Id)], ct);
        return configs.ConvertAll(c =>
        {
            var runs = running.TryGetValue(c.Id, out var item);
            var stopping = StopDecision.IsStopping(c.IsDisabled, c.IsRemoving, runs);
            return new StorageConfigDto(
                c.Id, c.RootPath, c.OwnerId, c.OwnerName, coverage.Serves(c.OwnerId), c.IsDisabled,
                stopping, c.AssetCount, stopping && runs ? item : null);
        });
    }
}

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
        [AsParameters] StorageConfigRows rows,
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
        [AsParameters] StorageConfigRows rows,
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
        [AsParameters] StorageConfigRows rows,
        CancellationToken ct)
        => await stopper.StopAsync(configId, StopAction.Disable, ct) switch
        {
            StopOutcome.NotFound => Results.NotFound(),
            StopOutcome.Refused => Stopping(),
            _ => await RowAsync(rows, configId, Results.Ok, ct),
        };

    internal static async Task<IResult> EnableAsync(
        Guid configId,
        ClaimsPrincipal caller,
        [FromServices] IAdminStorageConfigService service,
        [AsParameters] StorageConfigRows rows,
        CancellationToken ct)
    {
        if (!Guid.TryParse(caller.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId))
            return Results.Unauthorized();

        return await service.EnableAsync(configId, callerId, ct) switch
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
    /// <returns>204, 202 with the row, 404, or 409 while a disable of it is stopping.</returns>
    internal static async Task<IResult> RemoveAsync(
        Guid configId,
        [FromServices] IStorageConfigStopper stopper,
        [AsParameters] StorageConfigRows rows,
        CancellationToken ct)
        => await stopper.StopAsync(configId, StopAction.Remove, ct) switch
        {
            StopOutcome.Removed => Results.NoContent(),
            StopOutcome.NotFound => Results.NotFound(),
            StopOutcome.Refused => Stopping(),
            _ => await RowAsync(rows, configId, row => Results.Accepted(null, row), ct),
        };

    private static async Task<IResult> RowAsync(
        StorageConfigRows rows, Guid configId, Func<StorageConfigDto, IResult> found, CancellationToken ct)
        => await rows.FindAsync(configId, ct) is { } row ? found(row) : Results.NotFound();

    private static IResult Stopping()
        => ApiProblems.Problem(StatusCodes.Status409Conflict, ErrorCodes.StorageConfigStopping, ProblemMessages.StorageConfigStopping);
}
