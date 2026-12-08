using Anichron.API.Infrastructure;
using Anichron.Core.Work;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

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

public static class WorkScheduleEndpoints
{
    public static IEndpointRouteBuilder MapWorkScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.WorkSchedules.Group).WithTags("Work schedules")
                       .RequireAdmin();
        group.MapGet(string.Empty, ListAsync)
             .Produces<List<WorkScheduleDto>>();
        return app;
    }

    internal static async Task<Ok<List<WorkScheduleDto>>> ListAsync(
        [FromServices] IWorkScheduleReader schedules,
        [FromServices] IWorkerPresenceReader workers,
        [FromServices] IClock clock,
        CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        var kinds = await schedules.ListAsync(now, ct);
        var coverage = await workers.CoverageAsync(now, ct);
        return TypedResults.Ok(kinds.Select(kind => ToDto(kind, coverage)).ToList());
    }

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
