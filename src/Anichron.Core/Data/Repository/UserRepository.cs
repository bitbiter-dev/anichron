using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public interface IUserRepository
{
    Task<bool> AnyAsync(CancellationToken ct);
    Task<bool> AnyByUsernameAsync(string username, CancellationToken ct);
    Task<bool> AnyByEmailAsync(string email, CancellationToken ct);
    Task<User?> FindByIdAsync(Guid id, CancellationToken ct);
    /// <summary>What an access token for user <paramref name="id"/> must still say, read from the committed row.</summary>
    /// <param name="id">The user.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns><see langword="null"/> when there is no such user.</returns>
    Task<UserAccess?> FindAccessAsync(Guid id, CancellationToken ct);
    Task<User?> FindByCredentialAsync(string credential, CancellationToken ct);
    Task<User?> FindByUsernameAsync(string username, CancellationToken ct);
    Task<List<User>> FindAdminsAsync(int take, CancellationToken ct);
    Task<List<User>> GetAllAsync(CancellationToken ct);
    Task<User?> FindByIdWithConfigsAsync(Guid id, CancellationToken ct);
    Task<int> CountAssetsAsync(Guid userId, CancellationToken ct);
    void Add(User user);

    /// <summary>Changes a user under a lock on their row, so two account changes queue instead of overwriting each other.</summary>
    /// <typeparam name="T">The change's result.</typeparam>
    /// <param name="userId">The user to change.</param>
    /// <param name="change">Gets the committed user with their storage configs, or <see langword="null"/> when gone, and the only way to renew their stamp. Saved and committed when it returns.</param>
    /// <param name="ct">Cancels the change.</param>
    /// <returns>What <paramref name="change"/> returns.</returns>
    Task<T> ChangeAccountAsync<T>(Guid userId, Func<User?, Action<Guid>, Task<T>> change, CancellationToken ct);
}

public sealed class EfUserRepository(AnichronDbContext db) : IUserRepository
{
    public Task<bool> AnyAsync(CancellationToken ct)
        => db.Users.AnyAsync(ct);

    public Task<bool> AnyByUsernameAsync(string username, CancellationToken ct)
        => db.Users.AnyAsync(u => u.Username == username, ct);

    public Task<bool> AnyByEmailAsync(string email, CancellationToken ct)
        => db.Users.AnyAsync(u => u.Email == email, ct);

    public async Task<User?> FindByIdAsync(Guid id, CancellationToken ct)
        => await db.Users.FindAsync([id], ct);

    public Task<UserAccess?> FindAccessAsync(Guid id, CancellationToken ct)
        => db.Users.Where(u => u.Id == id).Select(u => new UserAccess(u.SecurityStamp, u.IsAdmin, u.MustChangePassword)).FirstOrDefaultAsync(ct);

    public Task<User?> FindByCredentialAsync(string credential, CancellationToken ct)
        => db.Users.FirstOrDefaultAsync(
            u => u.Username == credential || u.Email == credential, ct);

    public Task<User?> FindByUsernameAsync(string username, CancellationToken ct)
        => db.Users.FirstOrDefaultAsync(u => u.Username == username, ct);

    public Task<List<User>> FindAdminsAsync(int take, CancellationToken ct)
        => db.Users.Where(u => u.IsAdmin).Take(take).ToListAsync(ct);

    public Task<List<User>> GetAllAsync(CancellationToken ct)
        => db.Users.Include(u => u.StorageConfigs).OrderBy(u => u.Username).ToListAsync(ct);

    public Task<User?> FindByIdWithConfigsAsync(Guid id, CancellationToken ct)
        => db.Users.Include(u => u.StorageConfigs).FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<int> CountAssetsAsync(Guid userId, CancellationToken ct)
        => db.MediaAssets.CountedForAdmin().CountAsync(a => a.StorageConfig.UserId == userId, ct);

    public void Add(User user)
        => db.Users.Add(user);

    // Stryker disable all
    public async Task<T> ChangeAccountAsync<T>(Guid userId, Func<User?, Action<Guid>, Task<T>> change, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "Users" WHERE "Id" = {userId} FOR NO KEY UPDATE
            """).ToListAsync(ct);
        foreach (var stale in db.ChangeTracker.Entries<User>().Where(e => e.Entity.Id == userId).ToList())
            stale.State = EntityState.Detached;
        var user = await db.Users.Include(u => u.StorageConfigs).SingleOrDefaultAsync(u => u.Id == userId, ct);

        var result = await change(user, stamp => db.Entry(user ?? throw new InvalidOperationException("No user to renew.")).Property(u => u.SecurityStamp).CurrentValue = stamp);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }
}

/// <summary>The part of a user's row an access token carries.</summary>
/// <param name="SecurityStamp">The current security stamp.</param>
/// <param name="IsAdmin">Whether the user is an admin.</param>
/// <param name="MustChangePassword">Whether the user's password must change.</param>
public sealed record UserAccess(Guid SecurityStamp, bool IsAdmin, bool MustChangePassword);
