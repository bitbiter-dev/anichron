using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.EntityFrameworkCore;

namespace Anichron.API.Services;

public enum EnableOutcome
{
    Enabled = 1,

    /// <summary>The config is stopping, so it cannot be enabled until its running work has ended.</summary>
    Refused = 2,

    NotFound = 3,
}

public interface IAdminStorageConfigService
{
    /// <summary>Assigns a root path to a user, and queues the new config's first crawl.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="rootPath">The path, inside the originals folder.</param>
    /// <param name="requestedBy">The admin, the crawl's requester.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<ServiceResult<UserStorageConfig, IAddStorageConfigError>> AddAsync(
        Guid userId, string rootPath, Guid requestedBy, CancellationToken ct);

    /// <summary>Enables a disabled config and queues a crawl so it catches up.</summary>
    /// <param name="configId">The config.</param>
    /// <param name="requestedBy">The admin, the crawl's requester.</param>
    /// <param name="ct">Cancels the write.</param>
    Task<EnableOutcome> EnableAsync(Guid configId, Guid requestedBy, CancellationToken ct);
}

public sealed class AdminStorageConfigService(
    IUserRepository users,
    IUserStorageConfigRepository storageConfigs,
    IWorkItemReader items,
    IWorkQueue queue,
    IGuidFactory guidFactory,
    IUnitOfWork unitOfWork) : IAdminStorageConfigService
{
    public async Task<ServiceResult<UserStorageConfig, IAddStorageConfigError>> AddAsync(
        Guid userId, string rootPath, Guid requestedBy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rootPath);
        var canonicalPath = StoragePath.Canonicalize(rootPath);
        if (canonicalPath is null || !StoragePath.IsInsideOriginals(canonicalPath))
            return new PathInvalid();

        var user = await users.FindByIdAsync(userId, ct);
        if (user is null)
            return new UserNotFound();

        var existingRootPaths = await storageConfigs.GetAllRootPathsAsync(ct);
        if (existingRootPaths.Contains(canonicalPath, StringComparer.Ordinal))
            return new PathAlreadyAssigned();
        if (StoragePath.FindOverlap(existingRootPaths, canonicalPath) is not null)
            return new PathOverlaps();

        var config = new UserStorageConfig
        {
            Id = guidFactory.NewGuid(),
            UserId = userId,
            RootPath = canonicalPath,
        };

        storageConfigs.Add(config);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(StorageConfigIndexNames.RootPathUnique))
        {
            return new PathAlreadyAssigned();
        }

        await queue.EnqueueAsync(CrawlPayload.For(config.Id), requestedBy, ct);
        return config;
    }

    public async Task<EnableOutcome> EnableAsync(Guid configId, Guid requestedBy, CancellationToken ct)
    {
        var config = await storageConfigs.FindByIdAsync(configId, ct);
        if (config is null)
            return EnableOutcome.NotFound;
        if (!config.IsDisabled)
            return EnableOutcome.Enabled;
        if (config.IsRemoving || (await items.RunningByConfigAsync([configId], ct)).Count > 0)
            return EnableOutcome.Refused;

        config.IsDisabled = false;
        await unitOfWork.SaveChangesAsync(ct);
        await queue.EnqueueAsync(CrawlPayload.For(configId), requestedBy, ct);
        return EnableOutcome.Enabled;
    }
}
