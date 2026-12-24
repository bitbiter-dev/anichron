using Anichron.Core.Domain;

namespace Anichron.Testing.Domain;

public static class TestUsers
{
    public static User New(
        Guid id = default,
        string username = "",
        string email = "",
        string passwordHash = "",
        bool isAdmin = false,
        bool isDisabled = false,
        bool mustChangePassword = false,
        Guid securityStamp = default,
        ICollection<UserStorageConfig>? storageConfigs = null)
        => new()
        {
            Id = id,
            Username = username,
            Email = email,
            PasswordHash = passwordHash,
            IsAdmin = isAdmin,
            IsDisabled = isDisabled,
            MustChangePassword = mustChangePassword,
            SecurityStamp = securityStamp,
            StorageConfigs = storageConfigs ?? [],
        };
}
