using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByHashWithUserAsync(string tokenHash, CancellationToken ct);
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct);
    void Add(RefreshToken token);
    Task<TokenRotation> RotateAsync(Guid tokenId, RefreshToken successor, CancellationToken ct);
    Task RevokeAllActiveByUserIdAsync(Guid userId, Instant revokedAt, CancellationToken ct);

    /// <summary>Revokes the token if it is still active.</summary>
    /// <param name="tokenId">The token to revoke.</param>
    /// <param name="revokedAt">When it is revoked.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null once it is revoked; otherwise the successor a rotation already gave it, if any.</returns>
    Task<Guid?> RevokeUnlessRotatedAsync(Guid tokenId, Instant revokedAt, CancellationToken ct);
    Task<int> DeleteExpiredAsync(Instant before, CancellationToken ct);
}

public enum TokenRotation
{
    Rotated = 0,
    Lost = 1,
}

public sealed class EfRefreshTokenRepository(AnichronDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> FindByHashWithUserAsync(string tokenHash, CancellationToken ct)
        => db.RefreshTokens
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.ReplacedBy)
            .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct)
        => db.RefreshTokens.AsNoTracking().Include(r => r.ReplacedBy).FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

    public void Add(RefreshToken token)
        => db.RefreshTokens.Add(token);

    // Stryker disable all
    public async Task<TokenRotation> RotateAsync(Guid tokenId, RefreshToken successor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.RefreshTokens.Add(successor);
        await db.SaveChangesAsync(ct);

        var rotated = await db.RefreshTokens
            .Where(t => t.Id == tokenId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, successor.CreatedAt)
                .SetProperty(t => t.ReplacedById, successor.Id), ct);

        if (rotated == 0)
        {
            await tx.RollbackAsync(ct);
            db.Entry(successor).State = EntityState.Detached;
            return TokenRotation.Lost;
        }

        await tx.CommitAsync(ct);
        return TokenRotation.Rotated;
    }

    // Stryker disable all
    public Task RevokeAllActiveByUserIdAsync(Guid userId, Instant revokedAt, CancellationToken ct)
        => db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, revokedAt), ct);

    // Stryker disable all
    public async Task<Guid?> RevokeUnlessRotatedAsync(Guid tokenId, Instant revokedAt, CancellationToken ct)
    {
        var revoked = await db.RefreshTokens
            .Where(t => t.Id == tokenId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, revokedAt), ct);
        return revoked > 0
            ? null
            : await db.RefreshTokens.Where(t => t.Id == tokenId).Select(t => t.ReplacedById).FirstOrDefaultAsync(ct);
    }

    // Stryker disable all
    public Task<int> DeleteExpiredAsync(Instant before, CancellationToken ct)
        => db.RefreshTokens.Where(t => t.ExpiresAt < before).ExecuteDeleteAsync(ct);
}
