using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Anichron.API.Tests.Unit.Services;

public sealed class BootstrapResetServiceTests
{
    private sealed class TestFixture
    {
        private readonly Dictionary<string, string?> _settings = [];
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IRefreshTokenRepository RefreshTokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public ISignInFailures SignInFailures { get; } = Substitute.For<ISignInFailures>();
        public IPasswordHasher PasswordHasher { get; } = new Argon2PasswordHasher();
        public FakeLogger<BootstrapResetService> Logger { get; } = new();

        public TestFixture()
            => UnitOfWork
                .ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
                .Returns(callInfo => callInfo.Arg<Func<Task>>()());

        public TestFixture With(string key, string value)
        {
            _settings[key] = value;
            return this;
        }

        public TestFixture WithResetRequested() => With("ADMIN_RESET", "true");

        public User Admin(string username)
        {
            var admin = new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                IsAdmin = true,
                Email = $"{username}@example.com",
                PasswordHash = "old_hash",
            };
            Users.FindByIdAsync(admin.Id, Arg.Any<CancellationToken>()).Returns(admin);
            return admin;
        }

        public User Member(string username)
        {
            var member = Admin(username);
            member.IsAdmin = false;
            return member;
        }

        public TestFixture WithUserByUsername(string username, User? user)
        {
            Users.FindByUsernameAsync(username, Arg.Any<CancellationToken>()).Returns(user);
            return this;
        }

        public TestFixture WithAdmins(List<User> admins)
        {
            Users.FindAdminsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(admins);
            return this;
        }

        public BootstrapResetService CreateTestee()
        {
            var clock = Substitute.For<IClock>();
            var reset = new PasswordResetService(
                Users, UnitOfWork, clock, Substitute.For<IGuidFactory>(), PasswordHasher, RefreshTokens, SignInFailures);
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(_settings).Build();
            return new BootstrapResetService(Users, reset, configuration, Logger);
        }

        public async Task ShouldHaveChangedNothingAsync()
        {
            await UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
            await RefreshTokens.DidNotReceive()
                .RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
            Logger.Collector.GetSnapshot().Should()
                .NotContain(r => r.Message.Contains("Temporary password", StringComparison.Ordinal));
        }

        public string LoggedPassphraseFor(string username)
            => Logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Level == LogLevel.Warning
                    && r.Message.StartsWith($"Temporary password for admin '{username}': ", StringComparison.Ordinal))
                .Which.GetStructuredStateValue("TemporaryPassword")!;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task ResetIfRequestedAsync_NotRequested_ChangesNothing(string? configured)
    {
        var fixture = new TestFixture();
        if (configured is not null)
            fixture.With("ADMIN_RESET", configured);
        fixture.WithAdmins([fixture.Admin("admin")]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await fixture.ShouldHaveChangedNothingAsync();
        await fixture.Users.DidNotReceive().FindAdminsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetIfRequestedAsync_NotABoolean_FailsTheRunAndChangesNothing()
    {
        var fixture = new TestFixture().With("ADMIN_RESET", "yes");
        fixture.WithAdmins([fixture.Admin("admin")]);

        var act = () => fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        await fixture.ShouldHaveChangedNothingAsync();
    }

    [Fact]
    public async Task ResetIfRequestedAsync_SingleAdmin_LogsAPassphraseThatSignsInAndEndsTheSessionsAndWrongTries()
    {
        var fixture = new TestFixture().WithResetRequested();
        var admin = fixture.Admin("admin");
        fixture.WithAdmins([admin]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        var passphrase = fixture.LoggedPassphraseFor("admin");
        var verifies = await fixture.PasswordHasher.VerifiesAsync(passphrase, admin.PasswordHash);
        Assert.Multiple(() =>
        {
            passphrase.ShouldBeThreeListedWords();
            verifies.Should().BeTrue();
            admin.MustChangePassword.Should().BeTrue();
        });
        await fixture.RefreshTokens.Received(1)
            .RevokeAllActiveByUserIdAsync(admin.Id, Arg.Any<Instant>(), Arg.Any<CancellationToken>());
        await fixture.SignInFailures.Received(1).ClearAsync(
            Arg.Is<IReadOnlyCollection<string>>(names => string.Join(",", names) == "admin,admin@example.com"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetIfRequestedAsync_TargetUsernameNamesAnAdmin_ResetsThatAdmin()
    {
        var fixture = new TestFixture().WithResetRequested().With("ADMIN_RESET_USERNAME", "alice");
        var alice = fixture.Admin("alice");
        fixture.WithUserByUsername("alice", alice).WithAdmins([fixture.Admin("admin"), alice]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        (await fixture.PasswordHasher.VerifiesAsync(fixture.LoggedPassphraseFor("alice"), alice.PasswordHash)).Should().BeTrue();
    }

    [Fact]
    public async Task ResetIfRequestedAsync_TargetUsernameNamesAMember_MakesThemAnAdminAndResetsThemInOneSave()
    {
        var fixture = new TestFixture().WithResetRequested().With("ADMIN_RESET_USERNAME", "mira");
        var mira = fixture.Member("mira");
        fixture.WithUserByUsername("mira", mira).WithAdmins([]);
        var adminWhenSaved = false;
        fixture.UnitOfWork.When(u => u.SaveChangesAsync(Arg.Any<CancellationToken>())).Do(_ => adminWhenSaved = mira.IsAdmin);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        var verifies = await fixture.PasswordHasher.VerifiesAsync(fixture.LoggedPassphraseFor("mira"), mira.PasswordHash);
        Assert.Multiple(() =>
        {
            mira.IsAdmin.Should().BeTrue();
            adminWhenSaved.Should().BeTrue();
            verifies.Should().BeTrue();
        });
    }

    [Fact]
    public async Task ResetIfRequestedAsync_TargetUsernameNamesADisabledUser_EnablesThem()
    {
        var fixture = new TestFixture().WithResetRequested().With("ADMIN_RESET_USERNAME", "mira");
        var mira = fixture.Member("mira");
        mira.IsDisabled = true;
        fixture.WithUserByUsername("mira", mira).WithAdmins([]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        (mira.IsAdmin, mira.IsDisabled).Should().Be((true, false));
    }

    [Fact]
    public async Task ResetIfRequestedAsync_SingleDisabledAdmin_EnablesThem()
    {
        var fixture = new TestFixture().WithResetRequested();
        var admin = fixture.Admin("admin");
        admin.IsDisabled = true;
        fixture.WithAdmins([admin]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        (admin.IsAdmin, admin.IsDisabled).Should().Be((true, false));
    }

    [Fact]
    public async Task ResetIfRequestedAsync_TargetUsernameNamesNoUser_ChangesNothing()
    {
        var fixture = new TestFixture().WithResetRequested().With("ADMIN_RESET_USERNAME", "ghost");
        fixture.WithUserByUsername("ghost", null).WithAdmins([fixture.Admin("admin")]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await fixture.ShouldHaveChangedNothingAsync();
        fixture.Logger.LatestRecord.Message.Should().Contain("ADMIN_RESET").And.Contain("'ghost'");
    }

    [Fact]
    public async Task ResetIfRequestedAsync_NoAdmins_ChangesNothing()
    {
        var fixture = new TestFixture().WithResetRequested().WithAdmins([]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await fixture.ShouldHaveChangedNothingAsync();
        fixture.Logger.LatestRecord.Message.Should().Contain("ADMIN_RESET");
    }

    [Fact]
    public async Task ResetIfRequestedAsync_SeveralAdminsAndNoneNamed_ChangesNothing()
    {
        var fixture = new TestFixture().WithResetRequested();
        fixture.WithAdmins([fixture.Admin("admin"), fixture.Admin("alice")]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await fixture.ShouldHaveChangedNothingAsync();
        fixture.Logger.LatestRecord.Message.Should().Contain("ADMIN_RESET_USERNAME");
    }

    [Fact]
    public async Task ResetIfRequestedAsync_AdminGoneBeforeTheReset_SaysSoAndLogsNoPassphrase()
    {
        var fixture = new TestFixture().WithResetRequested();
        fixture.WithAdmins([new User { Id = Guid.NewGuid(), Username = "admin", IsAdmin = true }]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        await fixture.ShouldHaveChangedNothingAsync();
        fixture.Logger.LatestRecord.Message.Should().Be("ADMIN_RESET is true but admin 'admin' was removed before the reset.");
    }
}
