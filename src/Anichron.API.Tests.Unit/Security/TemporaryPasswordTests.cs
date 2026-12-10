using Anichron.API.Security;
using Anichron.Core.Domain;

namespace Anichron.API.Tests.Unit.Security;

public sealed class TemporaryPasswordTests
{
    [Fact]
    public void Issue_ReturnsAPassphraseTheUsersNewHashVerifies()
    {
        var hasher = new Argon2PasswordHasher();
        var user = new User { PasswordHash = "previous hash" };

        var passphrase = TemporaryPassword.Issue(user, hasher);

        Assert.Multiple(() =>
        {
            passphrase.ShouldBeThreeListedWords();
            hasher.Verify(passphrase, user.PasswordHash).Should().BeTrue();
        });
    }

    [Fact]
    public void Issue_ForcesAPasswordChange()
    {
        var user = new User { MustChangePassword = false };

        TemporaryPassword.Issue(user, Substitute.For<IPasswordHasher>());

        user.MustChangePassword.Should().BeTrue();
    }
}
