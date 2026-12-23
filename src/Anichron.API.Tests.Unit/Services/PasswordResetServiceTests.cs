using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Tests.Unit.Services;

public sealed class PasswordResetServiceTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 1, 1, 12, 0, 0);
    private static readonly Guid NewStamp = Guid.Parse("57a30000-0000-0000-0000-00000000000a");

    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IRefreshTokenRepository RefreshTokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public ISignInFailures SignInFailures { get; } = Substitute.For<ISignInFailures>();
        public IPasswordHashing Hashing { get; } = Substitute.For<IPasswordHashing>();
        public IPasswordHasher PasswordHasher { get; }
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        public AccountLock Lock { get; private set; }
        public bool HashedUnderTheLock { get; private set; }
        private readonly IClock _clock = Substitute.For<IClock>();

        public TestFixture()
        {
            _clock.GetCurrentInstant().Returns(Now);
            GuidFactory.NewGuid().Returns(NewStamp);
            Lock = AccountLock.On<string?>(Users, (User?)null);
            PasswordHasher = new FakePasswordHasher(Hashing);
            Hashing.Hash(Arg.Any<string>()).Returns(call =>
            {
                HashedUnderTheLock |= Lock.Held;
                return HashOf(call.Arg<string>());
            });
            Hashing.Verify(Arg.Any<string>(), Arg.Any<string?>())
                .Returns(call => call.ArgAt<string?>(1) == HashOf(call.ArgAt<string>(0)));
        }

        public User WithUser()
        {
            var user = new User
            {
                SecurityStamp = Guid.Empty,
                Id = Guid.NewGuid(),
                Username = "mira",
                Email = "mira@example.com",
                PasswordHash = "old_hash",
                MustChangePassword = false,
            };
            Lock = AccountLock.On<string?>(Users, user);
            return user;
        }

        private static string HashOf(string password) => $"hash of {password}";

        public PasswordResetService CreateTestee() => new(
            Users, _clock, GuidFactory, PasswordHasher, RefreshTokens, SignInFailures);
    }

    [Fact]
    public async Task ResetAsync_UserNotFound_ReturnsNullAndChangesNothing()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();

        var result = await fixture.CreateTestee().ResetAsync(userId, CancellationToken.None);

        result.Should().BeNull();
        fixture.Lock.Locked.Should().Equal(userId);
        fixture.Lock.Renewals.Should().BeEmpty();
        await fixture.RefreshTokens.DidNotReceive()
            .RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
        await fixture.SignInFailures.DidNotReceive().ClearAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetAsync_ReturnsThreeListedWordsWhoseHashIsStored()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        var passphrase = (await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None))!;

        passphrase.ShouldBeThreeListedWords();
        (await fixture.PasswordHasher.VerifiesAsync(passphrase, user.PasswordHash)).Should().BeTrue();
    }

    [Fact]
    public async Task ResetAsync_HashesBeforeTakingTheLock()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        fixture.Hashing.Received(1).Hash(Arg.Any<string>());
        fixture.HashedUnderTheLock.Should().BeFalse("Argon2 would hold the lock for its whole pass");
    }

    [Fact]
    public async Task ResetAsync_ForcesAPasswordChange()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        user.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task ResetAsync_RevokesEverySessionAndClearsTheUsernameAndEmail_UnderTheLock()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();
        var calls = new List<string>();
        fixture.RefreshTokens
            .When(r => r.RevokeAllActiveByUserIdAsync(user.Id, Now, Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add($"revoke, locked: {fixture.Lock.Held}"));
        fixture.SignInFailures
            .When(f => f.ClearAsync(Arg.Is<IReadOnlyCollection<string>>(names => string.Join(",", names) == "mira,mira@example.com"), Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add($"clear, locked: {fixture.Lock.Held}"));

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        calls.Should().Equal("revoke, locked: True", "clear, locked: True");
        fixture.Lock.Saved.Should().Be(1);
    }

    [Fact]
    public async Task ResetAsync_RenewsTheStamp()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        fixture.Lock.Locked.Should().Equal(user.Id);
        fixture.Lock.Renewals.Should().Equal(NewStamp);
    }

    [Fact]
    public async Task RestoreAdminAsync_MakesTheUserAnEnabledAdminInTheReset()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();
        user.IsDisabled = true;

        var passphrase = (await fixture.CreateTestee().RestoreAdminAsync(user.Id, CancellationToken.None))!;

        var verifies = await fixture.PasswordHasher.VerifiesAsync(passphrase, user.PasswordHash);
        Assert.Multiple(() =>
        {
            (user.IsAdmin, user.IsDisabled).Should().Be((true, false));
            verifies.Should().BeTrue();
            fixture.Lock.Renewals.Should().Equal(NewStamp);
        });
    }
}
