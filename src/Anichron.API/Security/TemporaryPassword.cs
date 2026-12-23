using Anichron.Core.Domain;

namespace Anichron.API.Security;

public static class TemporaryPassword
{
    /// <summary>Gives the user a new temporary password, which forces a password change.</summary>
    /// <param name="user">The user, changed in place and not saved.</param>
    /// <param name="hashing">The reserved hash of the passphrase.</param>
    /// <returns>The passphrase, to pass on to the user.</returns>
    public static string Issue(User user, IPasswordHashing hashing)
    {
        var passphrase = Passphrase.Generate();
        user.PasswordHash = hashing.Hash(passphrase);
        user.MustChangePassword = true;
        return passphrase;
    }
}
