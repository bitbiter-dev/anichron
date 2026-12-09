using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public record EnabledConfigWithOwner(Guid Id, string RootPath, Guid OwnerId, string OwnerName);

/// <summary>A storage config as an admin sees it.</summary>
/// <param name="Id">The config.</param>
/// <param name="RootPath">Its root path.</param>
/// <param name="OwnerId">Its owner.</param>
/// <param name="OwnerName">Its owner's username.</param>
/// <param name="IsDisabled">Whether an admin disabled it.</param>
/// <param name="IsRemoving">Whether it is being removed.</param>
/// <param name="AssetCount">Every asset of the config, missing and soft-deleted ones included.</param>
public record StorageConfigWithOwner(
    Guid Id, string RootPath, Guid OwnerId, string OwnerName, bool IsDisabled, bool IsRemoving, int AssetCount);

public interface IUserStorageConfigRepository
{
    Task<UserStorageConfig?> FindByIdAsync(Guid configId, CancellationToken ct);
    Task<UserStorageConfig?> FindByRootPathAsync(string rootPath, CancellationToken ct);
    Task<string[]> GetAllRootPathsAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetAllEnabledAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetEnabledByUserIdAsync(Guid userId, CancellationToken ct);
    Task<bool> AnyEnabledByUserIdAsync(Guid userId, CancellationToken ct);
    Task<List<EnabledConfigWithOwner>> ListEnabledWithOwnersAsync(CancellationToken ct);

    /// <summary>Every config, disabled ones included, by owner name and then path.</summary>
    /// <param name="ownerId">Only this owner's configs, or null for every config.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<List<StorageConfigWithOwner>> ListWithOwnersAsync(Guid? ownerId, CancellationToken ct);

    Task<StorageConfigWithOwner?> FindWithOwnerAsync(Guid configId, CancellationToken ct);
    void Add(UserStorageConfig config);
}

public sealed class EfUserStorageConfigRepository(AnichronDbContext db) : IUserStorageConfigRepository
{
    public Task<UserStorageConfig?> FindByIdAsync(Guid configId, CancellationToken ct)
        => db.StorageConfigs.FirstOrDefaultAsync(s => s.Id == configId, ct);

    public Task<UserStorageConfig?> FindByRootPathAsync(string rootPath, CancellationToken ct)
        => db.StorageConfigs.FirstOrDefaultAsync(s => s.RootPath == rootPath, ct);

    public Task<string[]> GetAllRootPathsAsync(CancellationToken ct)
        => db.StorageConfigs.Select(s => s.RootPath).ToArrayAsync(ct);

    public Task<List<UserStorageConfig>> GetAllEnabledAsync(CancellationToken ct)
        => db.StorageConfigs.Where(s => !s.IsDisabled).ToListAsync(ct);

    public Task<List<UserStorageConfig>> GetEnabledByUserIdAsync(Guid userId, CancellationToken ct)
        => EnabledOf(userId).ToListAsync(ct);

    public Task<bool> AnyEnabledByUserIdAsync(Guid userId, CancellationToken ct)
        => EnabledOf(userId).AnyAsync(ct);

    internal IQueryable<UserStorageConfig> EnabledOf(Guid userId)
        => db.StorageConfigs.Where(s => s.UserId == userId && !s.IsDisabled);

    public Task<List<EnabledConfigWithOwner>> ListEnabledWithOwnersAsync(CancellationToken ct)
        => EnabledWithOwners().ToListAsync(ct);

    internal IQueryable<EnabledConfigWithOwner> EnabledWithOwners()
        => from s in db.StorageConfigs
           where !s.IsDisabled
           join u in db.Users on s.UserId equals u.Id
           orderby u.Username, s.RootPath
           select new EnabledConfigWithOwner(s.Id, s.RootPath, u.Id, u.Username);

    public Task<List<StorageConfigWithOwner>> ListWithOwnersAsync(Guid? ownerId, CancellationToken ct)
        => WithOwners(ownerId is { } id ? db.StorageConfigs.Where(s => s.UserId == id) : db.StorageConfigs)
            .ToListAsync(ct);

    public Task<StorageConfigWithOwner?> FindWithOwnerAsync(Guid configId, CancellationToken ct)
        => WithOwners(db.StorageConfigs.Where(s => s.Id == configId)).FirstOrDefaultAsync(ct);

    internal IQueryable<StorageConfigWithOwner> WithOwners(IQueryable<UserStorageConfig> configs)
    {
        var assets = db.MediaAssets.CountedForAdmin();
        return from s in configs.IgnoreQueryFilters()
               join u in db.Users on s.UserId equals u.Id
               orderby u.Username, s.RootPath
               select new StorageConfigWithOwner(
                   s.Id, s.RootPath, u.Id, u.Username, s.IsDisabled, s.IsRemoving,
                   assets.Count(a => a.StorageConfigId == s.Id));
    }

    public void Add(UserStorageConfig config)
        => db.StorageConfigs.Add(config);
}
