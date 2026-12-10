using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace Anichron.API.Endpoints;

public sealed record PatchInteractionRequest(bool? Starred = null, bool? Liked = null, bool? Hidden = null);

public sealed record PatchInteractionsRequest(
    [property: Length(1, MediaEndpoints.MaxInteractedAssets)] IReadOnlyList<Guid> AssetIds,
    bool Hidden);

/// <summary>What a batch interaction changed.</summary>
/// <param name="Applied">The requested ids it applied to: the caller's visible assets.</param>
public sealed record InteractionsAppliedDto(IReadOnlyList<Guid> Applied);

public sealed record PurgeRequest([property: Length(1, MediaEndpoints.MaxPurgedAssets)] IReadOnlyList<Guid> AssetIds);

/// <summary>What a purge request queued.</summary>
/// <param name="Accepted">The requested ids that will be purged, plus the videos of accepted Live Photos.</param>
public sealed record PurgeAcceptedDto(IReadOnlyList<Guid> Accepted);

public static class MediaEndpoints
{
    internal const int PageSize = 60;
    internal const int MaxPurgedAssets = 1000;
    internal const int MaxInteractedAssets = 1000;

    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var assets = app.MapGroup(ApiPaths.Assets.Group).WithTags("Media").RequireUser();
        assets.MapPatch(ApiPaths.Assets.Interaction, PatchInteractionAsync)
              .Produces<AssetInteractionDto>()
              .Produces(StatusCodes.Status404NotFound);
        assets.MapPatch(ApiPaths.Assets.Interactions, PatchInteractionsAsync);
        assets.MapGet(ApiPaths.Assets.Hidden, GetHiddenAsync)
              .Produces<HiddenAssetsPageDto>()
              .ProducesValidationProblem();
        assets.MapGet(ApiPaths.Assets.Undated, GetUndatedAsync)
              .Produces<UndatedAssetsPageDto>()
              .ProducesValidationProblem();
        assets.MapGet(ApiPaths.Assets.SoftDeleted, GetSoftDeletedAsync)
              .Produces<SoftDeletedAssetsPageDto>()
              .ProducesValidationProblem();
        assets.MapPost(ApiPaths.Assets.Purges, RequestPurgeAsync);
        return app;
    }

    /// <summary>Queues a purge of the caller's soft-deleted assets, one work item per storage config.</summary>
    /// <param name="request">The assets to purge.</param>
    /// <param name="user">The caller.</param>
    /// <param name="reader">Decides which ids are accepted.</param>
    /// <param name="queue">Takes the purges.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>
    /// 202 with the accepted ids; ids outside the caller's soft-deleted assets, or of a config disabled meanwhile, are left
    /// out without a trace.
    /// </returns>
    internal static async Task<Results<Accepted<PurgeAcceptedDto>, ValidationProblem, UnauthorizedHttpResult>> RequestPurgeAsync(
        PurgeRequest request,
        ClaimsPrincipal user,
        [FromServices] ISoftDeletedAssetReader reader,
        [FromServices] IWorkQueue queue,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return TypedResults.Unauthorized();
        if (AssetCountProblem(request.AssetIds, MaxPurgedAssets) is { } problem)
            return problem;

        var requested = request.AssetIds.Distinct().ToList();

        var accepted = await reader.ResolvePurgeAsync(userId, requested, ct);
        HashSet<Guid> refused = [];
        foreach (var config in accepted.GroupBy(target => target.StorageConfigId))
        {
            var enqueued = await queue.EnqueueAsync(new AssetPurgePayload(config.Key, [.. config.Select(target => target.AssetId)]), userId, ct);
            if (enqueued is null)
                refused.Add(config.Key);
        }

        return TypedResults.Accepted(
            (string?)null,
            new PurgeAcceptedDto([.. accepted.Where(target => !refused.Contains(target.StorageConfigId)).Select(target => target.AssetId)]));
    }

    internal static async Task<IResult> GetSoftDeletedAsync(
        string? after,
        ClaimsPrincipal user,
        [FromServices] ISoftDeletedAssetReader reader,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        KeysetCursor? cursor = null;
        if (after is not null && (cursor = KeysetCursors.Parse(after)) is null)
            return KeysetCursors.InvalidAfter();

        var page = await reader.ReadPageAsync(userId, cursor, PageSize, ct);
        return Results.Ok(new SoftDeletedAssetsPageDto(
            [.. page.Items.Select(AssetDtoMapper.ToDto)],
            page.Next is { } next ? KeysetCursors.Format(next) : null,
            page.Total));
    }

    internal static Task<IResult> GetHiddenAsync(
        string? after,
        ClaimsPrincipal user,
        [FromServices] IAssetViewReader reader,
        CancellationToken ct)
        => GetPageAsync(
            after,
            user,
            reader,
            cursor => take => new HiddenAssets(cursor, take),
            HiddenAssets.CursorOf,
            page => new HiddenAssetsPageDto(
                [.. page.Items.Select(view => new HiddenAssetDto(AssetDtoMapper.ToDto(view, burst: null), view.HiddenAt!.Value))],
                NextOf(page),
                page.Total),
            ct);

    internal static Task<IResult> GetUndatedAsync(
        string? after,
        ClaimsPrincipal user,
        [FromServices] IAssetViewReader reader,
        CancellationToken ct)
        => GetPageAsync(
            after,
            user,
            reader,
            cursor => take => new UndatedAssets(cursor, take),
            UndatedAssets.CursorOf,
            page => new UndatedAssetsPageDto(
                [.. page.Items.Select(view => new UndatedAssetDto(AssetDtoMapper.ToDto(view, burst: null), view.ModifiedAt))],
                NextOf(page),
                page.Total),
            ct);

    private static async Task<IResult> GetPageAsync<TPage>(
        string? after,
        ClaimsPrincipal user,
        IAssetViewReader reader,
        Func<KeysetCursor?, Func<int, IAssetSelection>> selection,
        Func<AssetView, KeysetCursor> cursorOf,
        Func<AssetPage, TPage> dto,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        KeysetCursor? cursor = null;
        if (after is not null && (cursor = KeysetCursors.Parse(after)) is null)
            return KeysetCursors.InvalidAfter();

        return Results.Ok(dto(await reader.ReadPageAsync(userId, selection(cursor), cursorOf, PageSize, ct)));
    }

    private static string? NextOf(AssetPage page) => page.Next is { } next ? KeysetCursors.Format(next) : null;

    /// <summary>Hides or unhides several of the caller's assets in one write.</summary>
    /// <param name="request">The assets and whether to hide them.</param>
    /// <param name="user">The caller.</param>
    /// <param name="interactions">Writes the change.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>200 with the applied ids; ids not visible to the caller are left out without a trace.</returns>
    internal static async Task<Results<Ok<InteractionsAppliedDto>, ValidationProblem, UnauthorizedHttpResult>> PatchInteractionsAsync(
        PatchInteractionsRequest request,
        ClaimsPrincipal user,
        [FromServices] IAssetInteractionWriter interactions,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return TypedResults.Unauthorized();
        if (AssetCountProblem(request.AssetIds, MaxInteractedAssets) is { } problem)
            return problem;

        var applied = await interactions.SetHiddenAsync(userId, [.. request.AssetIds.Distinct()], request.Hidden, ct);
        return TypedResults.Ok(new InteractionsAppliedDto(applied));
    }

    private static ValidationProblem? AssetCountProblem(IReadOnlyCollection<Guid> assetIds, int max)
        => assetIds.Count is 0 || assetIds.Count > max
            ? ApiProblems.InvalidField(ErrorCodes.InvalidAssetCount, "assetIds", $"assetIds must hold from 1 to {max} ids.")
            : null;

    internal static async Task<IResult> PatchInteractionAsync(
        Guid assetId,
        PatchInteractionRequest? request,
        ClaimsPrincipal user,
        [FromServices] IAssetInteractionWriter interactions,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var change = new InteractionChange(request?.Starred, request?.Liked, request?.Hidden);
        return await interactions.ApplyAsync(userId, assetId, change, ct) is { } state
            ? Results.Ok(AssetDtoMapper.ToDto(state))
            : Results.NotFound();
    }
}
