using Anichron.Core.Data.Repository;
using Anichron.Core.Work;

namespace Anichron.Worker.Work;

/// <summary>One schedule per active storage config the Worker serves.</summary>
/// <typeparam name="TPayload">The per-config kind scheduled.</typeparam>
/// <param name="workerState">Names the user a per-user Worker serves.</param>
public sealed class StorageConfigSchedules<TPayload>(WorkerState workerState)
    : IWorkScheduleSource
    where TPayload : IStorageConfigPayload<TPayload>
{
    public async Task<IReadOnlyList<IWorkSchedule>> SchedulesAsync(IServiceProvider services, CancellationToken ct)
    {
        var repository = services.GetRequiredService<IUserStorageConfigRepository>();
        var served = workerState.ResolvedUserId is { } userId
            ? await repository.GetEnabledByUserIdAsync(userId, ct)
            : await repository.GetAllEnabledAsync(ct);
        return [.. served.Select(config => new WorkSchedule<TPayload>(TPayload.For(config.Id)))];
    }
}
