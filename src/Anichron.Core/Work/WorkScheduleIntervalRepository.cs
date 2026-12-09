using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public interface IWorkScheduleIntervalRepository
{
    /// <summary>Changes a kind's stored interval, written by the next save.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="intervalHours">The new interval, in whole hours.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>False when the kind has no stored interval.</returns>
    Task<bool> SetAsync(WorkKind kind, int intervalHours, CancellationToken ct);

    /// <summary>Stores <see cref="WorkPayloads.DefaultIntervals"/> for each kind without a row; a stored interval is kept.</summary>
    /// <param name="ct">Cancels the insert.</param>
    Task InsertMissingAsync(CancellationToken ct);
}

public sealed class EfWorkScheduleIntervalRepository(AnichronDbContext db) : IWorkScheduleIntervalRepository
{
    public async Task<bool> SetAsync(WorkKind kind, int intervalHours, CancellationToken ct)
    {
        if (await db.WorkScheduleIntervals.FirstOrDefaultAsync(i => i.Kind == kind, ct) is not { } interval)
            return false;
        interval.IntervalHours = intervalHours;
        return true;
    }

    // Stryker disable all
    public async Task InsertMissingAsync(CancellationToken ct)
    {
        var defaults = WorkPayloads.DefaultIntervals();
        string[] kinds = [.. defaults.Select(d => d.Kind.ToString())];
        int[] hours = [.. defaults.Select(d => d.Hours)];
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "WorkScheduleIntervals" ("Kind", "IntervalHours")
            SELECT * FROM unnest({kinds}, {hours})
            ON CONFLICT ("Kind") DO NOTHING
            """,
            ct);
    }
}
