using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

using static Anichron.API.Tests.Unit.Services.ServiceResults;

namespace Anichron.API.Tests.Unit.Services;

public sealed class AuthServiceTests
{
    private sealed class TestFixture
    {
        internal readonly IUserRepository Users = Substitute.For<IUserRepository>();
        private readonly IInviteRepository _invites = Substitute.For<IInviteRepository>();
        internal IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        private readonly IClock _clock = Substitute.For<IClock>();
        private readonly IGuidFactory _guidFactory = Substitute.For<IGuidFactory>();
        internal readonly IPasswordHasher PasswordHasher = Substitute.For<IPasswordHasher>();
        private readonly IRegistrationValidator _validator = Substitute.For<IRegistrationValidator>();
        internal readonly ILockoutService Lockout = Substitute.For<ILockoutService>();

        internal readonly ITokenService TokenService = Substitute.For<ITokenService>();
        internal readonly IRefreshTokenRepository RefreshTokens = Substitute.For<IRefreshTokenRepository>();
        internal readonly ILoginResponseFloor ResponseFloor = Substitute.For<ILoginResponseFloor>();

        public TestFixture()
        {
            _guidFactory.NewGuid().Returns(Guid.Empty);
            PasswordHasher.Hash(Arg.Any<string>()).Returns("hashed_value");
            _clock.GetCurrentInstant().Returns(Instant.FromUtc(2026, 1, 1, 12, 0, 0));
            TokenService.IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>()).Returns(new AuthTokens("access_token", "refresh_token", TimeSpan.FromMinutes(15), new User()));
            UnitOfWork
                .ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
                .Returns(callInfo => callInfo.Arg<Func<Task>>()());
            _invites.FindValidByHashAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>())
                .Returns(new Invite { Id = Guid.NewGuid(), CreatedByUserId = Guid.NewGuid() });
            _validator.ValidateIdentity(Arg.Any<string>(), Arg.Any<string>()).Returns((IIdentityRejection?)null);
            _validator.ValidateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns((IRegisterError?)null);
            _validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PasswordRejected?)null);
        }

        public TestFixture WithNoValidInvite()
        {
            _invites.FindValidByHashAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>())
                .Returns((Invite?)null);
            return this;
        }

        public TestFixture WithValidInvite(Invite invite)
        {
            _invites.FindValidByHashAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>())
                .Returns(invite);
            return this;
        }

        public TestFixture WithPasswordValid()
        {
            PasswordHasher.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
            return this;
        }

        public TestFixture WithUser(User user)
        {
            Users.FindByCredentialAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(user);
            return this;
        }

        public TestFixture WithUsernameExists()
        {
            Users.AnyByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
            return this;
        }

        public TestFixture WithEmailExists()
        {
            Users.AnyByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
            return this;
        }

        public TestFixture WithNormalizedUsernameExists(string normalizedUsername)
        {
            Users.AnyByUsernameAsync(normalizedUsername, Arg.Any<CancellationToken>()).Returns(true);
            return this;
        }

        public TestFixture WithValidationError(IRegisterError error)
        {
            _validator
                .ValidateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(error);
            return this;
        }

        public TestFixture WithSaveChangesThrows(Exception exception)
        {
            UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromException<int>(exception));
            return this;
        }

        public TestFixture WithTokenIssued(AuthTokens tokens)
        {
            TokenService.IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>()).Returns(tokens);
            return this;
        }

        public TestFixture WithTokenRefresh(string rawToken, ServiceResult<AuthTokens, IRefreshError> result)
        {
            TokenService.RefreshAsync(rawToken, Arg.Any<CancellationToken>()).Returns(result);
            return this;
        }

        public TestFixture WithUserById(Guid id, User? user)
        {
            Users.FindByIdAsync(id, Arg.Any<CancellationToken>()).Returns(user);
            return this;
        }

        public TestFixture WithPasswordValidationError(PasswordRejected error)
        {
            _validator
                .ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(error);
            return this;
        }

        public TestFixture WithLockedOut()
        {
            Lockout.IsLockedOut(Arg.Any<User>(), Arg.Any<Instant>()).Returns(true);
            return this;
        }

        public TestFixture WithIdentityValidationError(IIdentityRejection error)
        {
            _validator
                .ValidateIdentity(Arg.Any<string>(), Arg.Any<string>())
                .Returns(error);
            return this;
        }

        public AuthService CreateTestee() => new(
            Users, _invites, UnitOfWork, _clock, _guidFactory, PasswordHasher, _validator, TokenService, RefreshTokens, Lockout, ResponseFloor);
    }

    // ==========================================================================
    // RegisterAsync
    // ==========================================================================

    [Fact]
    public async Task RegisterAsync_ValidInput_ReturnsOkWithTokens()
    {
        var fixture = new TestFixture()
            .WithTokenIssued(new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), new User()));
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeTrue();
            result.Value().AccessToken.Should().Be("acc");
            result.Value().RefreshToken.Should().Be("ref");
        });
    }

    [Fact]
    public async Task RegisterAsync_ValidInput_AddsTheNewUserWithAHashedPassword()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        fixture.Users.Received(1).Add(Arg.Is<User>(u =>
            u.Username == "alice" && u.Email == "alice@example.com" && u.PasswordHash == "hashed_value"));
    }

    [Fact]
    public async Task RegisterAsync_ValidInput_IssuesTheTokenThenSavesOnceWithoutATransaction()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Received.InOrder(() =>
        {
            _ = fixture.TokenService.IssueAsync(Arg.Is<User>(u => u.Username == "alice"), Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.DidNotReceive().ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegisterAsync_NullUsername_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.RegisterAsync(null!, "alice@example.com", "password", "invite_token", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("username");
    }

    [Fact]
    public async Task RegisterAsync_NullEmail_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.RegisterAsync("alice", null!, "password", "invite_token", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("email");
    }

    [Fact]
    public async Task RegisterAsync_NullPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.RegisterAsync("alice", "alice@example.com", null!, "invite_token", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("password");
    }

    [Theory]
    [InlineData(typeof(PasswordTooShort))]
    [InlineData(typeof(PasswordTooLong))]
    [InlineData(typeof(PasswordPwned))]
    [InlineData(typeof(InvalidUsername))]
    [InlineData(typeof(InvalidEmail))]
    public async Task RegisterAsync_ValidationFails_ReturnsValidationError(Type errorType)
    {
        var validationError = NewError<IRegisterError>(errorType);
        var fixture = new TestFixture()
            .WithValidationError(validationError);
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(validationError);
        });
    }

    [Fact]
    public async Task RegisterAsync_DuplicateUsername_ReturnsUsernameTaken()
    {
        var fixture = new TestFixture()
            .WithUsernameExists();
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new UsernameTaken());
        });
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_ReturnsEmailTaken()
    {
        var fixture = new TestFixture()
            .WithEmailExists();
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new EmailTaken());
        });
    }

    [Fact]
    public async Task RegisterAsync_ConcurrentEmailUniqueViolation_ReturnsEmailTaken()
    {
        var fixture = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation("ix_users_email"));
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new EmailTaken());
        });
    }

    [Fact]
    public async Task RegisterAsync_ConcurrentUsernameUniqueViolation_ReturnsUsernameTaken()
    {
        var fixture = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation("ix_users_username"));
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new UsernameTaken());
        });
    }

    [Fact]
    public async Task RegisterAsync_ConcurrentViolationWithUnknownConstraintName_ThrowsUnreachableException()
    {
        var fixture = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation(null));
        var testee = fixture.CreateTestee();

        var act = async () => await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        await act.Should().ThrowAsync<UnreachableException>();
    }

    [Fact]
    public async Task RegisterAsync_InputNormalization_NormalizesBeforeChecking()
    {
        var fixture = new TestFixture()
            .WithNormalizedUsernameExists("alice");
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("  ALICE  ", "alice@example.com", "password", "invite_token", CancellationToken.None);

        result.Error().Should().Be(new UsernameTaken());
    }

    [Fact]
    public void HashInviteToken_SameInput_ProducesSameHash()
    {
        var hash1 = AuthService.HashInviteToken("my-token");
        var hash2 = AuthService.HashInviteToken("my-token");

        hash1.Should().Be(hash2);
    }

    [Fact]
    public void HashInviteToken_DifferentInputs_ProduceDifferentHashes()
    {
        var hash1 = AuthService.HashInviteToken("token-a");
        var hash2 = AuthService.HashInviteToken("token-b");

        hash1.Should().NotBe(hash2);
    }

    [Fact]
    public async Task RegisterAsync_InvalidInviteToken_ReturnsInviteTokenInvalid()
    {
        var testee = new TestFixture().WithNoValidInvite().CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "bad_token", CancellationToken.None);

        result.Error().Should().Be(new InviteTokenInvalid());
    }

    [Fact]
    public async Task RegisterAsync_NullInviteToken_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.RegisterAsync("alice", "alice@example.com", "password", null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("inviteToken");
    }

    [Fact]
    public async Task RegisterAsync_ValidInviteToken_MarksInviteAsUsed()
    {
        var invite = new Invite { Id = Guid.NewGuid(), CreatedByUserId = Guid.NewGuid() };
        var testee = new TestFixture().WithValidInvite(invite).CreateTestee();

        await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            invite.UsedAt.Should().NotBeNull();
            // GuidFactory mock returns Guid.Empty — verifies the FK points to the registered user.
            invite.UsedByUserId.Should().Be(Guid.Empty);
        });
    }

    [Fact]
    public async Task RegisterAsync_EmptyInviteToken_ReturnsInviteTokenInvalid()
    {
        var testee = new TestFixture().WithNoValidInvite().CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", string.Empty, CancellationToken.None);

        result.Error().Should().Be(new InviteTokenInvalid());
    }

    [Fact]
    public async Task RegisterAsync_ConcurrentInviteRace_ReturnsInviteTokenInvalid()
    {
        var fixture = new TestFixture()
            .WithSaveChangesThrows(new DbUpdateConcurrencyException("concurrency conflict", (Exception?)null));
        var testee = fixture.CreateTestee();

        var result = await testee.RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        result.Error().Should().Be(new InviteTokenInvalid());
    }

    // ==========================================================================
    // LoginAsync
    // ==========================================================================

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsOkWithTokens()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user)
            .WithTokenIssued(new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), new User()));
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "correct_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeTrue();
            result.Value().AccessToken.Should().Be("acc");
            result.Value().RefreshToken.Should().Be("ref");
        });
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_DoesNotRecordAFailedAttempt()
    {
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(new User { PasswordHash = "hashed_value" });
        var testee = fixture.CreateTestee();

        await testee.LoginAsync("alice", "correct_password", CancellationToken.None);

        await fixture.Lockout.DidNotReceive().RecordFailedAttemptAsync(Arg.Any<User>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ResetsTheLockoutIssuesTheTokenThenSavesOnce()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user);
        var testee = fixture.CreateTestee();

        await testee.LoginAsync("alice", "correct_password", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Lockout.PrepareReset(user);
            _ = fixture.TokenService.IssueAsync(user, Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.DidNotReceive().ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_NullUsernameOrEmail_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.LoginAsync(null!, "password", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("usernameOrEmail");
    }

    [Fact]
    public async Task LoginAsync_NullPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.LoginAsync("alice", null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("password");
    }

    [Fact]
    public async Task LoginAsync_WhitespaceCredential_ReturnsInvalidCredentials()
    {
        var testee = new TestFixture().CreateTestee();

        var result = await testee.LoginAsync("   ", "password", CancellationToken.None);

        result.Error().Should().Be(new InvalidCredentials());
    }

    [Fact]
    public async Task LoginAsync_UnknownUser_ReturnsInvalidCredentials()
    {
        var testee = new TestFixture().CreateTestee();

        var result = await testee.LoginAsync("ghost", "password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new InvalidCredentials());
        });
    }

    [Fact]
    public async Task LoginAsync_UnknownUser_VerifiesAgainstANullHashExactlyOnce()
    {
        var fixture = new TestFixture();

        await fixture.CreateTestee().LoginAsync("ghost", "password", CancellationToken.None);

        fixture.PasswordHasher.Received(1).Verify("password", null);
        fixture.PasswordHasher.DidNotReceive().Hash(Arg.Any<string>());
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsInvalidCredentials()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithUser(user);
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "wrong_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new InvalidCredentials());
        });
    }

    [Fact]
    public async Task LoginAsync_AccountDisabled_ReturnsAccountDisabled()
    {
        var user = new User { PasswordHash = "hashed_value", IsDisabled = true };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user);
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new AccountDisabled());
        });
    }

    [Fact]
    public async Task LoginAsync_AccountLocked_ReturnsLockedWithRetryAfterSeconds()
    {
        // Fixture clock is 2026-01-01T12:00:00Z; lock expires 60 s later.
        var user = new User
        {
            PasswordHash = "hashed_value",
            LockedUntil = Instant.FromUtc(2026, 1, 1, 12, 1, 0),
        };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user)
            .WithLockedOut();
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new AccountLocked(60));
        });
    }

    [Fact]
    public async Task LoginAsync_WrongPasswordAndNotLocked_DelegatesToLockoutService()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture().WithUser(user);
        var testee = fixture.CreateTestee();

        await testee.LoginAsync("alice", "wrong", CancellationToken.None);

        await fixture.Lockout.Received(1)
            .RecordFailedAttemptAsync(user, Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentialsNotLocked_ReturnsOk()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user);
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "password", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task LoginAsync_WrongPasswordDuringActiveLockout_DoesNotCallRecordFailed()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithUser(user)
            .WithLockedOut();
        var testee = fixture.CreateTestee();

        await testee.LoginAsync("alice", "wrong", CancellationToken.None);

        await fixture.Lockout.DidNotReceive()
            .RecordFailedAttemptAsync(Arg.Any<User>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_SuccessfulLogin_ResetsLockoutViaLockoutService()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user);
        var testee = fixture.CreateTestee();

        var result = await testee.LoginAsync("alice", "password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeTrue();
            fixture.Lockout.Received(1).PrepareReset(user);
        });
    }

    [Fact]
    public async Task LoginAsync_UnknownUser_PadsToTheFloorFromTheStartOfTheRequest()
    {
        var fixture = new TestFixture();
        fixture.ResponseFloor.Start().Returns(42L);

        await fixture.CreateTestee().LoginAsync("ghost", "password", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.ResponseFloor.Start();
            _ = fixture.Users.FindByCredentialAsync("ghost", Arg.Any<CancellationToken>());
            _ = fixture.ResponseFloor.PadAsync(42L, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_PadsAfterRecordingTheFailedAttempt()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture().WithUser(user);
        fixture.ResponseFloor.Start().Returns(42L);

        await fixture.CreateTestee().LoginAsync("alice", "wrong", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.ResponseFloor.Start();
            _ = fixture.Users.FindByCredentialAsync("alice", Arg.Any<CancellationToken>());
            _ = fixture.Lockout.RecordFailedAttemptAsync(user, Arg.Any<Instant>(), Arg.Any<CancellationToken>());
            _ = fixture.ResponseFloor.PadAsync(42L, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task LoginAsync_WrongPasswordDuringActiveLockout_PadsToTheFloor()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture().WithUser(user).WithLockedOut();

        await fixture.CreateTestee().LoginAsync("alice", "wrong", CancellationToken.None);

        await fixture.ResponseFloor.Received(1).PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_AccountDisabled_PadsToTheFloor()
    {
        var user = new User { PasswordHash = "hashed_value", IsDisabled = true };
        var fixture = new TestFixture().WithPasswordValid().WithUser(user);

        await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        await fixture.ResponseFloor.Received(1).PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_DoesNotPad()
    {
        var user = new User { PasswordHash = "hashed_value" };
        var fixture = new TestFixture().WithPasswordValid().WithUser(user);

        var result = await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await fixture.ResponseFloor.DidNotReceive().PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // RefreshAsync / RevokeAsync — thin delegation to ITokenService
    // ==========================================================================

    [Fact]
    public async Task RefreshAsync_DelegatesToTokenService_ReturnsItsResult()
    {
        ServiceResult<AuthTokens, IRefreshError> expected = new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), new User());
        var fixture = new TestFixture()
            .WithTokenRefresh("raw_token", expected);
        var testee = fixture.CreateTestee();

        var result = await testee.RefreshAsync("raw_token", CancellationToken.None);

        result.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task RevokeAsync_DelegatesToTokenService()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync("raw_token", CancellationToken.None);

        await fixture.TokenService.Received(1).RevokeAsync("raw_token", Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // ChangePasswordAsync
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_NullCurrentPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.ChangePasswordAsync(Guid.Empty, null!, "new_password", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("currentPassword");
    }

    [Fact]
    public async Task ChangePasswordAsync_NullNewPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.ChangePasswordAsync(Guid.Empty, "current_password", null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("newPassword");
    }

    [Fact]
    public async Task ChangePasswordAsync_UserNotFound_ReturnsCurrentPasswordWrong()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var fixture = new TestFixture().WithUserById(userId, null);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(userId, "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new CurrentPasswordWrong());
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrentPassword_ReturnsCurrentPasswordWrong()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new User { Id = userId, PasswordHash = "stored_hash" };
        var fixture = new TestFixture().WithUserById(userId, user);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(userId, "wrong_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new CurrentPasswordWrong());
        });
    }

    [Theory]
    [InlineData(typeof(PasswordTooShort))]
    [InlineData(typeof(PasswordTooLong))]
    [InlineData(typeof(PasswordPwned))]
    public async Task ChangePasswordAsync_NewPasswordFailsValidation_ReturnsValidationError(Type errorType)
    {
        var validationError = NewError<PasswordRejected>(errorType);
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new User { Id = userId, PasswordHash = "stored_hash" };
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid()
            .WithPasswordValidationError(validationError);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(userId, "current_password", "weak", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(validationError);
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_ReturnsANewSessionForTheChangedUser()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new User { Id = userId, PasswordHash = "stored_hash", MustChangePassword = true };
        var issued = new AuthTokens("new_access", "new_refresh", TimeSpan.FromMinutes(15), user);
        var issuedWhileMustChange = new List<bool>();
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid();
        fixture.TokenService.IssueAsync(user, Arg.Any<CancellationToken>()).Returns(call =>
        {
            issuedWhileMustChange.Add(call.Arg<User>().MustChangePassword);
            return issued;
        });
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(userId, "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Value().Should().BeSameAs(issued);
            issuedWhileMustChange.Should().Equal(false);
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_UpdatesPasswordHashAndClearsMustChangePassword()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new User { Id = userId, PasswordHash = "stored_hash", MustChangePassword = true };
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid();
        var testee = fixture.CreateTestee();

        await testee.ChangePasswordAsync(userId, "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            user.PasswordHash.Should().Be("hashed_value");
            user.MustChangePassword.Should().BeFalse();
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_SavesChangesAsync()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var fixture = new TestFixture()
            .WithUserById(userId, new User { Id = userId, PasswordHash = "stored_hash" })
            .WithPasswordValid();
        var testee = fixture.CreateTestee();

        await testee.ChangePasswordAsync(userId, "current_password", "new_password", CancellationToken.None);

        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_RevokesAllSessions()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new User { Id = userId, PasswordHash = "stored_hash" };
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid();
        var testee = fixture.CreateTestee();

        await testee.ChangePasswordAsync(userId, "current_password", "new_password", CancellationToken.None);

        await fixture.RefreshTokens.Received(1)
            .RevokeAllActiveByUserIdAsync(userId, Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // AdminCreateUserAsync
    // ==========================================================================

    [Fact]
    public async Task AdminCreateUserAsync_UsernameTaken_ReturnsUsernameTakenError()
    {
        var testee = new TestFixture().WithUsernameExists().CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        result.Error().Should().Be(new UsernameTaken());
    }

    [Fact]
    public async Task AdminCreateUserAsync_EmailTaken_ReturnsEmailTakenError()
    {
        var testee = new TestFixture().WithEmailExists().CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        result.Error().Should().Be(new EmailTaken());
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_TemporaryPasswordIsThreeListedWordsAndIsWhatGetsHashed()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        var temporaryPassword = result.Value().TemporaryPassword;
        temporaryPassword.ShouldBeThreeListedWords();
        fixture.PasswordHasher.Received(1).Hash(temporaryPassword);
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_UserAddedWithMustChangePasswordTrue()
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());
        var testee = fixture.CreateTestee();

        await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        capturedUser.Should().NotBeNull();
        capturedUser.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_UserAddedWithStoryYearTransitionEnabledTrue()
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());
        var testee = fixture.CreateTestee();

        await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        capturedUser.Should().NotBeNull();
        capturedUser.StoryYearTransitionEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdminCreateUserAsync_Success_CreatesUserWithTheRequestedAdminFlag(bool isAdmin)
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());
        var testee = fixture.CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", isAdmin, CancellationToken.None);

        Assert.Multiple(() =>
        {
            capturedUser!.IsAdmin.Should().Be(isAdmin);
            result.Value().IsAdmin.Should().Be(isAdmin);
        });
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_PasswordIsHashedBeforeStorage()
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());
        var testee = fixture.CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        Assert.Multiple(() =>
        {
            capturedUser!.PasswordHash.Should().Be("hashed_value");
            capturedUser.PasswordHash.Should().NotBe(result.Value().TemporaryPassword);
        });
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_NormalizesUsernameAndEmail()
    {
        var testee = new TestFixture().CreateTestee();

        var result = await testee.AdminCreateUserAsync("  Alice  ", "  Alice@Example.COM  ", false, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Value().Username.Should().Be("alice");
            result.Value().Email.Should().Be("alice@example.com");
        });
    }

    [Fact]
    public async Task AdminCreateUserAsync_DbUniqueViolationOnEmail_ReturnsEmailTakenError()
    {
        var testee = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation("ix_users_email"))
            .CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        result.Error().Should().Be(new EmailTaken());
    }

    [Fact]
    public async Task AdminCreateUserAsync_DbUniqueViolationOnUsername_ReturnsUsernameTakenError()
    {
        var testee = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation("ix_users_username"))
            .CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        result.Error().Should().Be(new UsernameTaken());
    }

    [Fact]
    public async Task AdminCreateUserAsync_UnknownConstraintViolation_ThrowsUnreachableException()
    {
        var testee = new TestFixture()
            .WithSaveChangesThrows(DatabaseErrors.UniqueViolation(null))
            .CreateTestee();

        var act = async () => await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        await act.Should().ThrowAsync<UnreachableException>();
    }

    [Fact]
    public async Task AdminCreateUserAsync_NullUsername_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.AdminCreateUserAsync(null!, "alice@example.com", false, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("username");
    }

    [Fact]
    public async Task AdminCreateUserAsync_NullEmail_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.AdminCreateUserAsync("alice", null!, false, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("email");
    }

    [Theory]
    [InlineData(typeof(InvalidUsername))]
    [InlineData(typeof(InvalidEmail))]
    public async Task AdminCreateUserAsync_IdentityValidationFails_ReturnsValidationError(Type errorType)
    {
        var validationError = NewError<IIdentityRejection>(errorType);
        var testee = new TestFixture()
            .WithIdentityValidationError(validationError)
            .CreateTestee();

        var result = await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(validationError);
        });
    }
}
