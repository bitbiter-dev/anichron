using Anichron.API.Security;
using Anichron.Core.Domain;

namespace Anichron.API.Tests.Unit.Security;

public sealed class TemporaryPasswordTests
{
    [Fact]
    public async Task Issue_ReturnsAPassphraseTheUsersNewHashVerifies()
    {
        using var hasher = new Argon2PasswordHasher();
        var user = new User { SecurityStamp = Guid.Empty, PasswordHash = "previous hash" };

        string passphrase;
        using (var hashing = await hasher.ReserveAsync(TestContext.Current.CancellationToken))
            passphrase = TemporaryPassword.Issue(user, hashing);

        var verifies = await hasher.VerifiesAsync(passphrase, user.PasswordHash);
        Assert.Multiple(() =>
        {
            passphrase.ShouldBeThreeListedWords();
            verifies.Should().BeTrue();
        });
    }

    [Fact]
    public void Issue_ForcesAPasswordChange()
    {
        var user = new User { SecurityStamp = Guid.Empty, MustChangePassword = false };

        TemporaryPassword.Issue(user, Substitute.For<IPasswordHashing>());

        user.MustChangePassword.Should().BeTrue();
    }
}
