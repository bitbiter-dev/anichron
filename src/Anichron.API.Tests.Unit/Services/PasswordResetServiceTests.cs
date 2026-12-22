using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Security;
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
        public ISignInFailures SignInFailures { get; } = Substitute.For<ISignInFailures>();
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
                Username = "mira",
                Email = "mira@example.com",
                PasswordHash = "old_hash",
                MustChangePassword = false,
            };
            Users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
            return user;
        }

        public PasswordResetService CreateTestee() => new(
            Users, UnitOfWork, _clock, PasswordHasher, RefreshTokens, SignInFailures);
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
    public async Task ResetAsync_ForcesAPasswordChange()
    {
        var fixture = new TestFixture();
        var user = fixture.WithUser();

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        user.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task ResetAsync_RevokesEverySessionAndClearsTheUsernameAndEmailThenSaves_InOneTransaction()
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
        fixture.SignInFailures
            .When(f => f.ClearAsync(Arg.Is<IReadOnlyCollection<string>>(names => string.Join(",", names) == "mira,mira@example.com"), Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add("clear"));
        fixture.UnitOfWork
            .When(u => u.SaveChangesAsync(Arg.Any<CancellationToken>()))
            .Do(_ => calls.Add("save"));

        await fixture.CreateTestee().ResetAsync(user.Id, CancellationToken.None);

        calls.Should().Equal("begin", "revoke", "clear", "save", "commit");
    }
}
