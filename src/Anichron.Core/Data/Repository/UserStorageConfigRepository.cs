using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public record EnabledConfigWithOwner(Guid Id, string RootPath, Guid OwnerId, string OwnerName);

public interface IUserStorageConfigRepository
{
    Task<UserStorageConfig?> FindByIdAsync(Guid configId, CancellationToken ct);
    Task<UserStorageConfig?> FindByRootPathAsync(string rootPath, CancellationToken ct);
    Task<string[]> GetAllRootPathsAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetAllEnabledAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetEnabledByUserIdAsync(Guid userId, CancellationToken ct);
    Task<bool> AnyEnabledByUserIdAsync(Guid userId, CancellationToken ct);
    Task<List<UserStorageConfig>> GetByUserIdAsync(Guid userId, CancellationToken ct);
    Task<List<EnabledConfigWithOwner>> ListEnabledWithOwnersAsync(CancellationToken ct);
    void Add(UserStorageConfig config);
    void Remove(UserStorageConfig config);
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

    public Task<List<UserStorageConfig>> GetByUserIdAsync(Guid userId, CancellationToken ct)
        => db.StorageConfigs.Where(s => s.UserId == userId).ToListAsync(ct);

    public Task<List<EnabledConfigWithOwner>> ListEnabledWithOwnersAsync(CancellationToken ct)
        => EnabledWithOwners().ToListAsync(ct);

    internal IQueryable<EnabledConfigWithOwner> EnabledWithOwners()
        => from s in db.StorageConfigs
           where !s.IsDisabled
           join u in db.Users on s.UserId equals u.Id
           orderby u.Username, s.RootPath
           select new EnabledConfigWithOwner(s.Id, s.RootPath, u.Id, u.Username);

    public void Add(UserStorageConfig config)
        => db.StorageConfigs.Add(config);

    public void Remove(UserStorageConfig config)
        => db.StorageConfigs.Remove(config);
}
