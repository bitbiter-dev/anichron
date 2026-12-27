using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public interface IRefreshTokenRepository
{
    Task<Guid?> FindUserIdByHashAsync(string tokenHash, CancellationToken ct);
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct);
    void Add(RefreshToken token);
    Task RevokeAllActiveByUserIdAsync(Guid userId, Instant revokedAt, CancellationToken ct);
    Task<int> DeleteExpiredAsync(Instant before, CancellationToken ct);
}

public sealed class EfRefreshTokenRepository(AnichronDbContext db) : IRefreshTokenRepository
{
    public Task<Guid?> FindUserIdByHashAsync(string tokenHash, CancellationToken ct)
        => db.RefreshTokens.Where(r => r.TokenHash == tokenHash).Select(r => (Guid?)r.UserId).FirstOrDefaultAsync(ct);

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct)
        => db.RefreshTokens.Include(r => r.ReplacedBy).FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

    public void Add(RefreshToken token)
        => db.RefreshTokens.Add(token);

    // Stryker disable all
    public Task RevokeAllActiveByUserIdAsync(Guid userId, Instant revokedAt, CancellationToken ct)
        => db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, revokedAt), ct);

    // Stryker disable all
    public Task<int> DeleteExpiredAsync(Instant before, CancellationToken ct)
        => db.RefreshTokens.Where(t => t.ExpiresAt < before).ExecuteDeleteAsync(ct);
}
