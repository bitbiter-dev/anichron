using Anichron.API.Infrastructure;
using Anichron.API.Services;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace Anichron.API.Endpoints;

/// <summary>A periodic kind and its schedules.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="IntervalHours">How long after a schedule's last finish it is due again.</param>
/// <param name="Lines">One per active storage config, by owner and root path, or one alone for a maintenance kind.</param>
public sealed record WorkScheduleDto(string Kind, int IntervalHours, IReadOnlyList<WorkScheduleLineDto> Lines);

/// <summary>When one schedule runs next.</summary>
/// <param name="OwnerName">The storage config's owner, or null for a maintenance kind.</param>
/// <param name="StorageConfigId">The storage config, or null for a maintenance kind.</param>
/// <param name="RootPath">The storage config's root, only when its owner has more than one active config.</param>
/// <param name="NextAt">The last finish plus the interval, or null when it never finished.</param>
/// <param name="State">Upcoming, Due, or Active while an item of it is queued or running.</param>
/// <param name="WorkItemId">The queued or running item, when Active.</param>
/// <param name="Served">Whether a running Worker serves the owner, or null for a maintenance kind.</param>
public sealed record WorkScheduleLineDto(
    string? OwnerName,
    Guid? StorageConfigId,
    string? RootPath,
    Instant? NextAt,
    string State,
    Guid? WorkItemId,
    bool? Served);

/// <summary>A kind's new interval.</summary>
/// <param name="IntervalHours">Whole hours from a schedule's last finish until it is due again.</param>
public sealed record SetWorkScheduleIntervalRequest(
    [property: Range(WorkScheduleInterval.MinHours, WorkScheduleInterval.MaxHours)] int IntervalHours);

public static class WorkScheduleEndpoints
{
    public static IEndpointRouteBuilder MapWorkScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.WorkSchedules.Group).WithTags("Work schedules")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListAsync)
             .Produces<List<WorkScheduleDto>>();
        group.MapPut(ApiPaths.WorkSchedules.ByKind, SetIntervalAsync);
        return app;
    }

    /// <summary>
    /// Sets a kind's interval. The next scheduler tick applies it to every schedule of the kind; queued and running
    /// items are left as they are.
    /// </summary>
    /// <param name="kind">The kind, spelled as the list spells it.</param>
    /// <param name="request">The new interval.</param>
    /// <param name="service">Stores it.</param>
    /// <param name="schedules">Reads the kind back.</param>
    /// <param name="workers">Tells which owners a running Worker serves.</param>
    /// <param name="clock">The instant the kind is read back at.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The kind as the list shows it, or 404 for a kind with no schedule.</returns>
    internal static async Task<Results<Ok<WorkScheduleDto>, ValidationProblem, NotFound>> SetIntervalAsync(
        string kind,
        SetWorkScheduleIntervalRequest request,
        [FromServices] IWorkScheduleService service,
        [FromServices] IWorkScheduleReader schedules,
        [FromServices] IWorkerPresenceReader workers,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        if (Named(kind) is not { } named)
            return TypedResults.NotFound();
        if (request.IntervalHours is < WorkScheduleInterval.MinHours or > WorkScheduleInterval.MaxHours)
        {
            return ApiProblems.InvalidField(
                ErrorCodes.InvalidScheduleInterval,
                "intervalHours",
                $"intervalHours must be from {WorkScheduleInterval.MinHours} to {WorkScheduleInterval.MaxHours}.");
        }

        if (!await service.SetIntervalAsync(named, request.IntervalHours, ct))
            return TypedResults.NotFound();

        var (kinds, coverage) = await ReadAsync(schedules, workers, clock, ct);
        return TypedResults.Ok(ToDto(kinds.First(schedule => schedule.Kind == named), coverage));
    }

    internal static async Task<Ok<List<WorkScheduleDto>>> ListAsync(
        [FromServices] IWorkScheduleReader schedules,
        [FromServices] IWorkerPresenceReader workers,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var (kinds, coverage) = await ReadAsync(schedules, workers, clock, ct);
        return TypedResults.Ok(kinds.Select(kind => ToDto(kind, coverage)).ToList());
    }

    private static async Task<(IReadOnlyList<KindSchedule> Kinds, WorkerCoverage Coverage)> ReadAsync(
        IWorkScheduleReader schedules, IWorkerPresenceReader workers, IClock clock, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        return (await schedules.ListAsync(now, ct), await workers.CoverageAsync(now, ct));
    }

    private static WorkKind? Named(string kind)
        => Enum.GetValues<WorkKind>().Where(named => named.ToString() == kind).Cast<WorkKind?>().FirstOrDefault();

    private static WorkScheduleDto ToDto(KindSchedule kind, WorkerCoverage coverage)
    {
        var shared = kind.Lines
            .Where(line => line.Config is not null)
            .GroupBy(line => line.Config!.OwnerId)
            .Where(owner => owner.Skip(1).Any())
            .Select(owner => owner.Key)
            .ToHashSet();
        return new WorkScheduleDto(
            kind.Kind.ToString(),
            (int)kind.Interval.TotalHours,
            [.. kind.Lines.Select(line => new WorkScheduleLineDto(
                line.Config?.OwnerName,
                line.Config?.Id,
                line.Config is { } config && shared.Contains(config.OwnerId) ? config.RootPath : null,
                line.Time.NextAt,
                line.Time.State.ToString(),
                line.Time.ActiveItemId,
                line.Config is { } owned ? coverage.Serves(owned.OwnerId) : null))]);
    }
}
