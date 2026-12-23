using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Services;

public interface IProfileService
{
    Task<bool> SetLanguageAsync(Guid userId, string? language, CancellationToken ct);
    Task<bool> SetOpeningAsync(Guid userId, bool enabled, CancellationToken ct);
    Task<bool> SetReactionsAsync(Guid userId, bool enabled, CancellationToken ct);
    Task<bool> SetYearChangeAsync(Guid userId, bool enabled, CancellationToken ct);
    Task<bool> SetGlassAsync(Guid userId, Glass? glass, CancellationToken ct);
}

public sealed class ProfileService(IUserRepository users, IUnitOfWork unitOfWork) : IProfileService
{
    public Task<bool> SetLanguageAsync(Guid userId, string? language, CancellationToken ct)
        => SetAsync(userId, user => user.Language = language, ct);

    public Task<bool> SetOpeningAsync(Guid userId, bool enabled, CancellationToken ct)
        => SetAsync(userId, user => user.StoryOpeningEnabled = enabled, ct);

    public Task<bool> SetReactionsAsync(Guid userId, bool enabled, CancellationToken ct)
        => SetAsync(userId, user => user.StoryReactionsEnabled = enabled, ct);

    public Task<bool> SetYearChangeAsync(Guid userId, bool enabled, CancellationToken ct)
        => SetAsync(userId, user => user.StoryYearChangeEnabled = enabled, ct);

    public Task<bool> SetGlassAsync(Guid userId, Glass? glass, CancellationToken ct)
        => SetAsync(userId, user => user.Glass = glass, ct);

    private Task<bool> SetAsync(Guid userId, Action<IUserSettings> set, CancellationToken ct)
        => Reapply.OnceAsync(unitOfWork, () => TrySetAsync(userId, set, ct));

    private async Task<bool> TrySetAsync(Guid userId, Action<IUserSettings> set, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null)
            return false;

        set(user);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}
