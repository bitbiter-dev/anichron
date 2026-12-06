using Anichron.Core.Data;
using Anichron.Core.Data.Repository;

namespace Anichron.API.Services;

public interface IProfileService
{
    Task<bool> SetLanguageAsync(Guid userId, string? language, CancellationToken ct);
}

public sealed class ProfileService(IUserRepository users, IUnitOfWork unitOfWork) : IProfileService
{
    public async Task<bool> SetLanguageAsync(Guid userId, string? language, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null)
            return false;

        user.Language = language;
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}
