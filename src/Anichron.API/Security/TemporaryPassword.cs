using Anichron.Core.Domain;

namespace Anichron.API.Security;

public static class TemporaryPassword
{
    /// <summary>Gives the user a new temporary password, which forces a password change.</summary>
    /// <param name="user">The user, changed in place and not saved.</param>
    /// <param name="hasher">Hashes the passphrase.</param>
    /// <returns>The passphrase, to pass on to the user.</returns>
    public static string Issue(User user, IPasswordHasher hasher)
    {
        var passphrase = Passphrase.Generate();
        user.PasswordHash = hasher.Hash(passphrase);
        user.MustChangePassword = true;
        return passphrase;
    }
}
