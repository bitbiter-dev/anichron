using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Work;

public interface IScheduleRunReader
{
    /// <summary>What the queue holds for each key, in one query.</summary>
    /// <param name="keys">The schedule keys asked about.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Every key asked about; <see cref="ScheduleRun.Never"/> for one no item carries.</returns>
    Task<IReadOnlyDictionary<string, ScheduleRun>> RunsAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
}

public sealed class EfScheduleRunReader(AnichronDbContext db) : IScheduleRunReader
{
    public async Task<IReadOnlyDictionary<string, ScheduleRun>> RunsAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var found = await RunsQuery(db, keys).ToDictionaryAsync(r => r.Key, r => r.Run, ct);
        return keys.Distinct().ToDictionary(key => key, key => found.GetValueOrDefault(key, ScheduleRun.Never));
    }

    internal static IQueryable<KeyedRun> RunsQuery(AnichronDbContext db, IReadOnlyCollection<string> keys)
        => db.WorkItems
            .Where(w => w.DedupKey != null && keys.Contains(w.DedupKey))
            .GroupBy(w => w.DedupKey!)
            .Select(g => new KeyedRun(
                g.Key,
                new ScheduleRun(
                    g.Max(w => w.FinishedAt),
                    g.Where(w => w.Status == WorkItemStatus.Queued || w.Status == WorkItemStatus.Running)
                        .OrderBy(w => w.Status == WorkItemStatus.Running ? 0 : 1)
                        .ThenBy(w => w.RequestedAt)
                        .Select(w => (Guid?)w.Id)
                        .FirstOrDefault())));

    internal sealed record KeyedRun(string Key, ScheduleRun Run);
}
