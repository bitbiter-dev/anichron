using Anichron.Core.Data.Repository;
using Anichron.Core.Work;

namespace Anichron.API.Endpoints.Admin;

/// <summary>Reads storage configs as rows of the list, with their Worker coverage and running items.</summary>
/// <param name="configs">Reads the configs.</param>
/// <param name="items">Reads each config's running item.</param>
/// <param name="workers">Reads which owners a running Worker serves.</param>
/// <param name="clock">Times the Worker coverage.</param>
public sealed class StorageConfigRowReader(
    IUserStorageConfigRepository configs,
    IWorkItemReader items,
    IWorkerPresenceReader workers,
    IClock clock)
{
    public async Task<List<StorageConfigDto>> ListAsync(Guid? ownerId, CancellationToken ct)
        => await RowsAsync(await configs.ListWithOwnersAsync(ownerId, ct), ct);

    public async Task<StorageConfigDto?> FindAsync(Guid configId, CancellationToken ct)
        => await configs.FindWithOwnerAsync(configId, ct) is { } config ? (await RowsAsync([config], ct))[0] : null;

    private async Task<List<StorageConfigDto>> RowsAsync(List<StorageConfigWithOwner> rows, CancellationToken ct)
    {
        var coverage = await workers.CoverageAsync(clock.GetCurrentInstant(), ct);
        var running = await items.RunningByConfigAsync([.. rows.Select(c => c.Id)], ct);
        return rows.ConvertAll(c =>
        {
            var runs = running.TryGetValue(c.Id, out var item);
            var stopping = StopDecision.IsStopping(c.IsDisabled, c.IsRemoving, runs);
            return new StorageConfigDto(
                c.Id, c.RootPath, c.OwnerId, c.OwnerName, coverage.Serves(c.OwnerId), c.IsDisabled,
                stopping, c.AssetCount, stopping && runs ? item : null);
        });
    }
}
