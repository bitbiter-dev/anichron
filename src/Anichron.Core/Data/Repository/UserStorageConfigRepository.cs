using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public record ActiveConfigWithOwner(Guid Id, string RootPath, Guid OwnerId, string OwnerName);

public interface IUserStorageConfigRepository
{
    Task<UserStorageConfig?> FindByIdAsync(Guid configId, CancellationToken ct);
    Task<UserStorageConfig?> FindByRootPathAsync(string rootPath, CancellationToken ct);
    Task<string[]> GetAllRootPathsAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetAllActiveAsync(CancellationToken ct);
    Task<List<UserStorageConfig>> GetActiveByUserIdAsync(Guid userId, CancellationToken ct);
    Task<bool> AnyActiveByUserIdAsync(Guid userId, CancellationToken ct);
    Task<List<UserStorageConfig>> GetByUserIdAsync(Guid userId, CancellationToken ct);
    Task<List<ActiveConfigWithOwner>> ListActiveWithOwnersAsync(CancellationToken ct);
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

    public Task<List<UserStorageConfig>> GetAllActiveAsync(CancellationToken ct)
        => db.StorageConfigs.Where(s => s.IsActive).ToListAsync(ct);

    public Task<List<UserStorageConfig>> GetActiveByUserIdAsync(Guid userId, CancellationToken ct)
        => ActiveOf(userId).ToListAsync(ct);

    public Task<bool> AnyActiveByUserIdAsync(Guid userId, CancellationToken ct)
        => ActiveOf(userId).AnyAsync(ct);

    internal IQueryable<UserStorageConfig> ActiveOf(Guid userId)
        => db.StorageConfigs.Where(s => s.UserId == userId && s.IsActive);

    public Task<List<UserStorageConfig>> GetByUserIdAsync(Guid userId, CancellationToken ct)
        => db.StorageConfigs.Where(s => s.UserId == userId).ToListAsync(ct);

    public Task<List<ActiveConfigWithOwner>> ListActiveWithOwnersAsync(CancellationToken ct)
        => ActiveWithOwners().ToListAsync(ct);

    internal IQueryable<ActiveConfigWithOwner> ActiveWithOwners()
        => from s in db.StorageConfigs
           where s.IsActive
           join u in db.Users on s.UserId equals u.Id
           orderby u.Username, s.RootPath
           select new ActiveConfigWithOwner(s.Id, s.RootPath, u.Id, u.Username);

    public void Add(UserStorageConfig config)
        => db.StorageConfigs.Add(config);

    public void Remove(UserStorageConfig config)
        => db.StorageConfigs.Remove(config);
}
