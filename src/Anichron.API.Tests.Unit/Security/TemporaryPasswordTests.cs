using Anichron.API.Security;
using Anichron.Testing.Domain;

namespace Anichron.API.Tests.Unit.Security;

public sealed class TemporaryPasswordTests
{
    [Fact]
    public async Task Issue_ReturnsAPassphraseTheUsersNewHashVerifies()
    {
        using var hasher = new Argon2PasswordHasher();
        var user = TestUsers.New(passwordHash: "previous hash");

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
        var user = TestUsers.New(mustChangePassword: false);

        TemporaryPassword.Issue(user, Substitute.For<IPasswordHashing>());

        user.MustChangePassword.Should().BeTrue();
    }
}
