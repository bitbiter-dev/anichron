using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Tests.Unit.Services;

public sealed class PasswordResetServiceTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 1, 1, 12, 0, 0);

    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IRefreshTokenRepository RefreshTokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public IPasswordHasher PasswordHasher { get; } = new Argon2PasswordHasher();
        private readonly IClock _clock = Substitute.For<IClock>();

        public TestFixture()
        {
            _clock.GetCurrentInstant().Returns(Now);
            UnitOfWork
                .ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
                .Returns(callInfo => callInfo.Arg<Func<Task>>()());
        }

        public User WithUser()
        {
            var user = new User
            {
                Id = Guid.NewGuid(),
                PasswordHash = "old_hash",
                MustChangePassword = false,
                FailedLoginAttempts = 7,
                LockedUntil = Now.Plus(Duration.FromHours(1)),
            };
            Users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
            return user;
        }

        public PasswordResetService CreateTestee() => new(
            Users, UnitOfWork, _clock, PasswordHasher, RefreshTokens, new LockoutService(UnitOfWork));
    }

    [Fact]
    public async Task ResetAsync_UserNotFound_ReturnsNullAndChangesNothing()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();

        var result = await fixture.CreateTestee().ResetAsync(userId, CancellationToken.None);

        result.Should().BeNull();
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await fixture.RefreshTokens.DidNotReceive()
            .RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetAsync_ReturnsThreeListedWordsWhoseHashIsStored()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        var passphrase = await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        passphrase!.Split('-').Should().HaveCount(3).And.OnlyContain(word => Passphrase.Words().Contains(word));
        fixture.PasswordHasher.Verify(passphrase, user.PasswordHash).Should().BeTrue();
    }

    [Fact]
    public async Task ResetAsync_ForcesAPasswordChangeAndClearsTheLockout()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            user.MustChangePassword.Should().BeTrue();
            user.FailedLoginAttempts.Should().Be(0);
            user.LockedUntil.Should().BeNull();
        });
    }

    [Fact]
    public async Task ResetAsync_RevokesEverySessionThenSaves_InOneTransaction()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();
        var calls = new List<string>();
        fixture.UnitOfWork
            .ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                calls.Add("begin");
                await callInfo.Arg<Func<Task>>()();
                calls.Add("commit");
            });
        fixture.RefreshTokens
            .When(r => r.RevokeAllActiveByUserIdAsync(user.Id, Now, Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add("revoke"));
        fixture.UnitOfWork
            .When(u => u.SaveChangesAsync(Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add("save"));

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        calls.Should().Equal("begin", "revoke", "save", "commit");
    }
}
