using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Services.Admin;

public interface IWorkScheduleService
{
    /// <summary>Stores a kind's new interval; the next scheduler tick applies it.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="intervalHours">The new interval, in whole hours.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>False when the kind has no schedule.</returns>
    Task<bool> SetIntervalAsync(WorkKind kind, int intervalHours, CancellationToken ct);
}

public sealed class WorkScheduleService(IWorkScheduleIntervalRepository intervals, IUnitOfWork unitOfWork)
    : IWorkScheduleService
{
    public async Task<bool> SetIntervalAsync(WorkKind kind, int intervalHours, CancellationToken ct)
    {
        if (!await intervals.SetAsync(kind, intervalHours, ct))
            return false;
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}
