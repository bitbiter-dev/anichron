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

        public TestFixture WithAdminByUsername(string username, User? admin)
        {
            Users.FindAdminByUsernameAsync(username, Arg.Any<CancellationToken>()).Returns(admin);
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
                Users, UnitOfWork, clock, PasswordHasher, RefreshTokens, SignInFailures);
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
        fixture.WithAdminByUsername("alice", alice).WithAdmins([fixture.Admin("admin"), alice]);

        await fixture.CreateTestee().ResetIfRequestedAsync(CancellationToken.None);

        (await fixture.PasswordHasher.VerifiesAsync(fixture.LoggedPassphraseFor("alice"), alice.PasswordHash)).Should().BeTrue();
    }

    [Fact]
    public async Task ResetIfRequestedAsync_TargetUsernameNamesNoAdmin_ChangesNothing()
    {
        var fixture = new TestFixture().WithResetRequested().With("ADMIN_RESET_USERNAME", "ghost");
        fixture.WithAdminByUsername("ghost", null).WithAdmins([fixture.Admin("admin")]);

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
