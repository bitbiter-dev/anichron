using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Services;

public interface IAdminUserService
{
    Task<List<User>> GetAllAsync(CancellationToken ct);
    Task<AdminUserDetail?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<ServiceResult<User, IUpdateUserError>> UpdateAsync(Guid callerId, Guid targetId, bool? isAdmin, bool? isDisabled, CancellationToken ct);
    Task<IDeleteUserError?> DeleteAsync(Guid callerId, Guid targetId, CancellationToken ct);
    Task<ServiceResult<string, IResetPasswordError>> ResetPasswordAsync(Guid callerId, Guid targetId, CancellationToken ct);
}

public sealed record AdminUserDetail(User User, int AssetCount);

public sealed class AdminUserService(
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IClock clock,
    IGuidFactory guidFactory,
    IRefreshTokenRepository refreshTokens,
    IPasswordResetService passwordReset,
    IUserStopper stopper) : IAdminUserService
{
    public Task<List<User>> GetAllAsync(CancellationToken ct)
        => users.GetAllAsync(ct);

    public async Task<AdminUserDetail?> GetByIdAsync(Guid id, CancellationToken ct)
        => await users.FindByIdWithConfigsAsync(id, ct) is { } user
            ? new AdminUserDetail(user, await users.CountAssetsAsync(id, ct))
            : null;

    public Task<ServiceResult<User, IUpdateUserError>> UpdateAsync(Guid callerId, Guid targetId, bool? isAdmin, bool? isDisabled, CancellationToken ct)
        => callerId == targetId
            ? Task.FromResult<ServiceResult<User, IUpdateUserError>>(new CannotModifySelf())
            : Reapply.OnceAsync(unitOfWork, () => TryUpdateAsync(targetId, isAdmin, isDisabled, ct));

    private async Task<ServiceResult<User, IUpdateUserError>> TryUpdateAsync(Guid targetId, bool? isAdmin, bool? isDisabled, CancellationToken ct)
    {
        var user = await users.FindByIdWithConfigsAsync(targetId, ct);
        if (user is null)
            return new UserNotFound();

        var adminChanges = isAdmin is { } admin && admin != user.IsAdmin;
        var disabledChanges = isDisabled is { } disabled && disabled != user.IsDisabled;
        if (!adminChanges && !disabledChanges)
            return user;

        user.IsAdmin = isAdmin ?? user.IsAdmin;
        user.IsDisabled = isDisabled ?? user.IsDisabled;
        user.RenewSecurityStamp(guidFactory.NewGuid());

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            if (disabledChanges && user.IsDisabled)
                await refreshTokens.RevokeAllActiveByUserIdAsync(targetId, clock.GetCurrentInstant(), ct);

            await unitOfWork.SaveChangesAsync(ct);
        }, ct);

        return user;
    }

    public async Task<IDeleteUserError?> DeleteAsync(Guid callerId, Guid targetId, CancellationToken ct)
    {
        if (callerId == targetId)
            return new CannotModifySelf();

        return await stopper.StopUserAsync(targetId, ct) switch
        {
            UserStopOutcome.Deleted => null,
            UserStopOutcome.Stopping => new UserWorkRunning(),
            _ => new UserNotFound(),
        };
    }

    public async Task<ServiceResult<string, IResetPasswordError>> ResetPasswordAsync(Guid callerId, Guid targetId, CancellationToken ct)
    {
        if (callerId == targetId)
            return new CannotModifySelf();

        return await passwordReset.ResetAsync(targetId, ct) is { } temporaryPassword
            ? temporaryPassword
            : new UserNotFound();
    }
}
