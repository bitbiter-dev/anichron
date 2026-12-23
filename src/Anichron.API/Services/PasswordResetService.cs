using Anichron.API.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Services;

public interface IPasswordResetService
{
    /// <summary>Gives the user a new temporary password, refuses every access token they hold, ends their sessions and clears the wrong sign-in tries of their username and email.</summary>
    /// <param name="userId">The user to reset.</param>
    /// <param name="ct">Cancels the reset.</param>
    /// <returns>The temporary password, or <see langword="null"/> when no such user exists.</returns>
    Task<string?> ResetAsync(Guid userId, CancellationToken ct);

    /// <summary>Resets the user as <see cref="ResetAsync"/> does, and makes them an enabled admin in the same save.</summary>
    /// <param name="userId">The user to make the admin.</param>
    /// <param name="ct">Cancels the reset.</param>
    /// <returns>The temporary password, or <see langword="null"/> when no such user exists.</returns>
    Task<string?> RestoreAdminAsync(Guid userId, CancellationToken ct);
}

public sealed class PasswordResetService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IClock clock,
    IGuidFactory guidFactory,
    IPasswordHasher passwordHasher,
    IRefreshTokenRepository refreshTokens,
    ISignInFailures signInFailures) : IPasswordResetService
{
    public Task<string?> ResetAsync(Guid userId, CancellationToken ct)
        => ResetChangingAsync(userId, static _ => { }, ct);

    public Task<string?> RestoreAdminAsync(Guid userId, CancellationToken ct)
        => ResetChangingAsync(userId, static user => (user.IsAdmin, user.IsDisabled) = (true, false), ct);

    private Task<string?> ResetChangingAsync(Guid userId, Action<User> change, CancellationToken ct)
        => Reapply.OnceAsync(unitOfWork, () => TryResetAsync(userId, change, ct));

    private async Task<string?> TryResetAsync(Guid userId, Action<User> change, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null)
            return null;

        change(user);

        string temporaryPassword;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
            temporaryPassword = TemporaryPassword.Issue(user, hashing);
        user.RenewSecurityStamp(guidFactory.NewGuid());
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
