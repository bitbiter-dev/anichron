using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public interface IWorkScheduleIntervalReader
{
    /// <summary>Every periodic kind's stored interval.</summary>
    /// <param name="ct">Cancels the read.</param>
    Task<IReadOnlyDictionary<WorkKind, Duration>> ReadAsync(CancellationToken ct);
}

public sealed class EfWorkScheduleIntervalReader(AnichronDbContext db) : IWorkScheduleIntervalReader
{
    public async Task<IReadOnlyDictionary<WorkKind, Duration>> ReadAsync(CancellationToken ct)
        => await db.WorkScheduleIntervals.AsNoTracking()
            .ToDictionaryAsync(i => i.Kind, i => Duration.FromHours(i.IntervalHours), ct);
}
