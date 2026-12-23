using Anichron.Core.Domain;

namespace Anichron.API.Security;

public sealed class TemporaryPassword
{
    private readonly string phrase;
    private readonly string hash;

    private TemporaryPassword(string phrase, string hash) => (this.phrase, this.hash) = (phrase, hash);

    /// <summary>Generates and hashes a temporary password, to give to a user later.</summary>
    /// <param name="hashing">The reserved hash of the passphrase.</param>
    /// <returns>The password, given to no one yet.</returns>
    public static TemporaryPassword Generate(IPasswordHashing hashing)
    {
        var phrase = Passphrase.Generate();
        return new(phrase, hashing.Hash(phrase));
    }

    /// <summary>Gives the user a new temporary password, which forces a password change.</summary>
    /// <param name="user">The user, changed in place and not saved.</param>
    /// <param name="hashing">The reserved hash of the passphrase.</param>
    /// <returns>The passphrase, to pass on to the user.</returns>
    public static string Issue(User user, IPasswordHashing hashing) => Generate(hashing).GiveTo(user);

    /// <summary>Sets the password and forces a password change.</summary>
    /// <param name="user">The user, changed in place and not saved.</param>
    /// <returns>The passphrase, to pass on to the user.</returns>
    public string GiveTo(User user)
    {
        user.PasswordHash = hash;
        user.MustChangePassword = true;
        return phrase;
    }
}
