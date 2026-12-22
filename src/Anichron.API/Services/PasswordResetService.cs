using Anichron.API.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;

namespace Anichron.API.Services;

public interface IPasswordResetService
{
    /// <summary>Gives the user a new temporary password, ends their sessions and clears the wrong sign-in tries of their username and email.</summary>
    /// <param name="userId">The user to reset.</param>
    /// <param name="ct">Cancels the reset.</param>
    /// <returns>The temporary password, or <see langword="null"/> when no such user exists.</returns>
    Task<string?> ResetAsync(Guid userId, CancellationToken ct);
}

public sealed class PasswordResetService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IClock clock,
    IPasswordHasher passwordHasher,
    IRefreshTokenRepository refreshTokens,
    ISignInFailures signInFailures) : IPasswordResetService
{
    public async Task<string?> ResetAsync(Guid userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null)
            return null;

        string temporaryPassword;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
            temporaryPassword = TemporaryPassword.Issue(user, hashing);
        var now = clock.GetCurrentInstant();

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            await refreshTokens.RevokeAllActiveByUserIdAsync(userId, now, ct);
            await signInFailures.ClearAsync([user.Username, user.Email], ct);
            await unitOfWork.SaveChangesAsync(ct);
        }, ct);

        return temporaryPassword;
    }
}
