using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

using static Anichron.API.Tests.Unit.Services.ServiceResults;

namespace Anichron.API.Tests.Unit.Services;

public sealed class AuthServiceTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid NewStamp = Guid.Parse("57a30000-0000-0000-0000-00000000000a");
    private static readonly Guid OtherStamp = Guid.Parse("57a30000-0000-0000-0000-00000000000b");

    private static AccessToken Token(Guid userId) => new(userId, Guid.Empty, Instant.MaxValue, IsAdmin: false, MustChangePassword: false);

    private sealed class TestFixture
    {
        internal readonly IUserRepository Users = Substitute.For<IUserRepository>();
        private readonly IInviteRepository _invites = Substitute.For<IInviteRepository>();
        internal IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        private readonly IClock _clock = Substitute.For<IClock>();
        internal readonly IGuidFactory GuidFactory = Substitute.For<IGuidFactory>();
        internal readonly IPasswordHashing Hashing = Substitute.For<IPasswordHashing>();
        internal readonly FakePasswordHasher PasswordHasher;
        internal readonly IRegistrationValidator Validator = Substitute.For<IRegistrationValidator>();
        internal ISignInFailures SignInFailures { get; private set; } = new FakeSignInFailures();
        private Instant now = Instant.FromUtc(2026, 1, 1, 12, 0, 0);

        internal readonly ITokenService TokenService = Substitute.For<ITokenService>();
        internal readonly IRefreshTokenRepository RefreshTokens = Substitute.For<IRefreshTokenRepository>();
        internal readonly ILoginResponseFloor ResponseFloor = Substitute.For<ILoginResponseFloor>();

        public TestFixture()
        {
            PasswordHasher = new FakePasswordHasher(Hashing);
            GuidFactory.NewGuid().Returns(Guid.Empty);
            Hashing.Hash(Arg.Any<string>()).Returns("hashed_value");
            _clock.GetCurrentInstant().Returns(_ => now);
            TokenService.IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>()).Returns(new AuthTokens("access_token", "refresh_token", TimeSpan.FromMinutes(15), TestUsers.New()));
            _invites.FindValidByHashAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>())
                .Returns(new Invite { Id = Guid.NewGuid(), CreatedByUserId = Guid.NewGuid() });
            Validator.ValidateIdentity(Arg.Any<string>(), Arg.Any<string>()).Returns((IIdentityRejection?)null);
            Validator.ValidateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns((IRegisterError?)null);
            Validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((PasswordRejected?)null);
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
            Hashing.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
            return this;
        }

        public TestFixture WithUser(User user)
        {
            Users.FindByCredentialAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(user);
            return WithLockedUser(user);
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
            Validator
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
            return WithLockedUser(user);
        }

        /// <summary>The user a change gets under the lock, which differs from the one read before it after a concurrent change.</summary>
        /// <param name="user">The committed user; <see langword="null"/> when gone.</param>
        public TestFixture WithLockedUser(User? user)
        {
            Lock = AccountLock.On<User?>(Users, user)
                .Serving<ServiceResult<AuthTokens, IChangePasswordError>>(Users)
                .Serving<ServiceResult<AuthTokens, ILoginError>>(Users);
            return this;
        }

        internal AccountLock Lock { get; private set; } = null!;

        /// <summary>Fails the test's call when hashing, verifying or checking a password runs under the lock.</summary>
        public TestFixture WithSlowWorkOutsideTheLock()
        {
            Hashing.Hash(Arg.Any<string>()).Returns(_ => Lock.Held ? throw new InvalidOperationException("Hashed under the lock.") : "hashed_value");
            Hashing.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(_ => Lock.Held ? throw new InvalidOperationException("Verified under the lock.") : true);
            Validator.ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(_ => Lock.Held ? throw new InvalidOperationException("Validated under the lock.") : (PasswordRejected?)null);
            return this;
        }

        public TestFixture WithPasswordValidationError(PasswordRejected error)
        {
            Validator
                .ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(error);
            return this;
        }

        public TestFixture WithSignInFailures(ISignInFailures signInFailures)
        {
            SignInFailures = signInFailures;
            return this;
        }

        public void Advance(Duration duration) => now += duration;

        public TestFixture WithIdentityValidationError(IIdentityRejection error)
        {
            Validator
                .ValidateIdentity(Arg.Any<string>(), Arg.Any<string>())
                .Returns(error);
            return this;
        }

        public AuthService CreateTestee() => new(
            Users, _invites, UnitOfWork, _clock, GuidFactory, PasswordHasher, Validator, TokenService, RefreshTokens, SignInFailures, ResponseFloor);
    }

    // ==========================================================================
    // RegisterAsync
    // ==========================================================================

    [Fact]
    public async Task RegisterAsync_ValidInput_ReturnsOkWithTokens()
    {
        var fixture = new TestFixture()
            .WithTokenIssued(new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), TestUsers.New()));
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
    public async Task RegisterAsync_ValidInput_HashesUnderOneReservationEndedBeforeIssuingTheToken()
    {
        var fixture = new TestFixture();

        await fixture.CreateTestee().RegisterAsync("alice", "alice@example.com", "password123", "invite", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Hashing.Hash("password123");
            fixture.Hashing.Dispose();
            _ = fixture.TokenService.IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>());
        });
        fixture.PasswordHasher.Reservations.Should().Be(1);
    }

    [Fact]
    public async Task RegisterAsync_HashingBusy_AddsNoUser()
    {
        var fixture = new TestFixture();
        fixture.PasswordHasher.Busy = true;

        var act = async () => await fixture.CreateTestee().RegisterAsync("alice", "alice@example.com", "password123", "invite", CancellationToken.None);

        await act.Should().ThrowAsync<PasswordHashingBusyException>();
        fixture.Users.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task RegisterAsync_ValidInput_IssuesTheTokenWithANewSecurityStamp()
    {
        var fixture = new TestFixture();
        fixture.GuidFactory.NewGuid().Returns(UserId, NewStamp);
        var stamps = new List<Guid>();
        fixture.TokenService.IssueAsync(Arg.Do<User>(user => stamps.Add(user.SecurityStamp)), Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access_token", "refresh_token", TimeSpan.FromMinutes(15), TestUsers.New()));

        await fixture.CreateTestee().RegisterAsync("alice", "alice@example.com", "password", "invite_token", CancellationToken.None);

        stamps.Should().Equal(NewStamp);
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
        var user = TestUsers.New(passwordHash: "hashed_value");
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(user)
            .WithTokenIssued(new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), TestUsers.New()));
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

        fixture.Hashing.Received(1).Verify("password", null);
        fixture.Hashing.DidNotReceive().Hash(Arg.Any<string>());
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsInvalidCredentials()
    {
        var user = TestUsers.New(passwordHash: "hashed_value");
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
        var user = TestUsers.New(passwordHash: "hashed_value", isDisabled: true);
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
    public async Task LoginAsync_AccountDisabled_PadsToTheFloor()
    {
        var user = TestUsers.New(passwordHash: "hashed_value", isDisabled: true);
        var fixture = new TestFixture().WithPasswordValid().WithUser(user);

        await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        await fixture.ResponseFloor.Received(1).PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_DoesNotPad()
    {
        var user = TestUsers.New(passwordHash: "hashed_value");
        var fixture = new TestFixture().WithPasswordValid().WithUser(user);

        var result = await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await fixture.ResponseFloor.DidNotReceive().PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ClearsTheTypedNameThenIssuesTheTokenUnderTheUsersLock()
    {
        var user = TestUsers.New(id: UserId, passwordHash: "hashed_value");
        var signInFailures = Substitute.For<ISignInFailures>();
        signInFailures.RecordAsync("mira", Arg.Any<Instant>(), Arg.Any<CancellationToken>())
            .Returns(new SignInFailureCount(1, Instant.FromUtc(2026, 1, 1, 12, 5, 0)));
        var fixture = new TestFixture().WithPasswordValid().WithUser(user).WithSignInFailures(signInFailures);
        var underTheLock = new List<bool>();
        signInFailures.When(f => f.ClearAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())).Do(_ => underTheLock.Add(fixture.Lock.Held));
        fixture.TokenService.When(t => t.IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>())).Do(_ => underTheLock.Add(fixture.Lock.Held));

        await fixture.CreateTestee().LoginAsync(" Mira ", "correct_password", CancellationToken.None);

        Received.InOrder(() =>
        {
            _ = signInFailures.ClearAsync(Arg.Is<IReadOnlyCollection<string>>(names => string.Join(",", names) == "mira"), Arg.Any<CancellationToken>());
            _ = fixture.TokenService.IssueAsync(user, Arg.Any<CancellationToken>());
        });
        Assert.Multiple(() =>
        {
            fixture.Lock.Locked.Should().Equal(UserId);
            underTheLock.Should().Equal(true, true);
            fixture.Lock.Saved.Should().Be(1);
        });
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_VerifiesOutsideTheLockAndIssuesTheSessionOfTheLockedUser()
    {
        var read = TestUsers.New(id: UserId, passwordHash: "hashed_value");
        var locked = TestUsers.New(id: UserId, passwordHash: "hashed_value", isAdmin: true);
        var fixture = new TestFixture().WithUser(read).WithLockedUser(locked).WithSlowWorkOutsideTheLock();

        var result = await fixture.CreateTestee().LoginAsync("mira", "correct_password", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await fixture.TokenService.Received(1).IssueAsync(locked, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_LocksNoOne()
    {
        var fixture = new TestFixture().WithUser(TestUsers.New(passwordHash: "hashed_value"));

        await fixture.CreateTestee().LoginAsync("alice", "wrong", CancellationToken.None);

        fixture.Lock.Locked.Should().BeEmpty();
    }

    public static TheoryData<string?> NoLongerTheVerifiedAccount => [(string?)null, "another hash"];

    [Theory]
    [MemberData(nameof(NoLongerTheVerifiedAccount))]
    public async Task LoginAsync_PasswordChangedOrUserGoneBeforeTheLock_AnswersAsAWrongPasswordAndStartsNoSession(string? hashUnderTheLock)
    {
        var signInFailures = Substitute.For<ISignInFailures>();
        signInFailures.RecordAsync("mira", Arg.Any<Instant>(), Arg.Any<CancellationToken>())
            .Returns(new SignInFailureCount(8, Instant.FromUtc(2026, 1, 1, 12, 5, 0)));
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(TestUsers.New(id: UserId, passwordHash: "hashed_value"))
            .WithLockedUser(hashUnderTheLock is null ? null : TestUsers.New(id: UserId, passwordHash: hashUnderTheLock))
            .WithSignInFailures(signInFailures);

        var result = await fixture.CreateTestee().LoginAsync("mira", "correct_password", CancellationToken.None);

        result.Error().Should().Be(new InvalidCredentials(2));
        await signInFailures.DidNotReceive().ClearAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
        await fixture.TokenService.DidNotReceive().IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>());
        await fixture.ResponseFloor.Received(1).PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_DisabledBeforeTheLock_ReturnsAccountDisabledAndStartsNoSession()
    {
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(TestUsers.New(id: UserId, passwordHash: "hashed_value"))
            .WithLockedUser(TestUsers.New(id: UserId, passwordHash: "hashed_value", isDisabled: true));

        var result = await fixture.CreateTestee().LoginAsync("mira", "correct_password", CancellationToken.None);

        result.Error().Should().Be(new AccountDisabled());
        await fixture.TokenService.DidNotReceive().IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_EnabledBeforeTheLock_StartsASession()
    {
        var fixture = new TestFixture()
            .WithPasswordValid()
            .WithUser(TestUsers.New(id: UserId, passwordHash: "hashed_value", isDisabled: true))
            .WithLockedUser(TestUsers.New(id: UserId, passwordHash: "hashed_value"));

        var result = await fixture.CreateTestee().LoginAsync("mira", "correct_password", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_CountsTheTryBeforeCheckingItThenPads()
    {
        var signInFailures = Substitute.For<ISignInFailures>();
        signInFailures.RecordAsync("alice", Arg.Any<Instant>(), Arg.Any<CancellationToken>())
            .Returns(new SignInFailureCount(1, Instant.FromUtc(2026, 1, 1, 12, 5, 0)));
        var fixture = new TestFixture().WithUser(TestUsers.New(passwordHash: "hashed_value")).WithSignInFailures(signInFailures);
        fixture.ResponseFloor.Start().Returns(42L);

        await fixture.CreateTestee().LoginAsync("alice", "wrong", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.ResponseFloor.Start();
            _ = signInFailures.RecordAsync("alice", Instant.FromUtc(2026, 1, 1, 12, 0, 0), Arg.Any<CancellationToken>());
            _ = fixture.Users.FindByCredentialAsync("alice", Arg.Any<CancellationToken>());
            fixture.Hashing.Verify("wrong", "hashed_value");
            _ = fixture.ResponseFloor.PadAsync(42L, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task LoginAsync_HashingBusy_RecordsNothingAndChecksNothing()
    {
        var signInFailures = Substitute.For<ISignInFailures>();
        var fixture = new TestFixture().WithSignInFailures(signInFailures);
        fixture.PasswordHasher.Busy = true;

        var act = async () => await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        await act.Should().ThrowAsync<PasswordHashingBusyException>();
        await signInFailures.DidNotReceive().RecordAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
        await fixture.Users.DidNotReceive().FindByCredentialAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_EndsTheReservationBeforePadding()
    {
        var fixture = new TestFixture().WithUser(TestUsers.New(passwordHash: "hashed_value"));

        await fixture.CreateTestee().LoginAsync("alice", "wrong", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Hashing.Verify("wrong", "hashed_value");
            fixture.Hashing.Dispose();
            _ = fixture.ResponseFloor.PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_EndsTheOneReservationBeforeIssuingTheToken()
    {
        var user = TestUsers.New(passwordHash: "hashed_value");
        var fixture = new TestFixture().WithPasswordValid().WithUser(user);

        await fixture.CreateTestee().LoginAsync("alice", "password", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Hashing.Dispose();
            _ = fixture.TokenService.IssueAsync(user, Arg.Any<CancellationToken>());
        });
        fixture.PasswordHasher.Reservations.Should().Be(1);
    }

    [Fact]
    public async Task LoginAsync_InACooldown_EndsTheReservationWithoutAHash()
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, "mira", times: 10);
        fixture.Hashing.ClearReceivedCalls();

        await fixture.CreateTestee().LoginAsync("mira", RightPassphrase, CancellationToken.None);

        fixture.Hashing.Received(1).Dispose();
        fixture.Hashing.DidNotReceiveWithAnyArgs().Verify(default!, default);
    }

    [Fact]
    public async Task LoginAsync_InACooldown_PadsToTheFloor()
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, "mira", times: 10);
        fixture.ResponseFloor.ClearReceivedCalls();

        await fixture.CreateTestee().LoginAsync("mira", "wrong", CancellationToken.None);

        await fixture.ResponseFloor.Received(1).PadAsync(Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // LoginAsync: wrong tries per typed name, the same for a real and an unknown name
    // ==========================================================================

    public static TheoryData<string> Names => ["mira", "ghost"];

    private const string RightPassphrase = "right passphrase";

    /// <summary>A fixture where mira exists with <see cref="RightPassphrase"/> and every other name is unknown.</summary>
    private sealed class SignInSequence
    {
        internal TestFixture Fixture { get; } = new();

        internal User Mira { get; }

        internal SignInSequence(bool disabled = false)
        {
            var mira = TestUsers.New(username: "mira", email: "mira@example.com", passwordHash: "mira hash", isDisabled: disabled);
            Mira = mira;
            Fixture.Users.FindByCredentialAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((User?)null);
            Fixture.Users.FindByCredentialAsync("mira", Arg.Any<CancellationToken>()).Returns(mira);
            Fixture.Users.FindByCredentialAsync("mira@example.com", Arg.Any<CancellationToken>()).Returns(mira);
            Fixture.Hashing.Verify(RightPassphrase, "mira hash").Returns(true);
            Fixture.WithLockedUser(mira);
        }
    }

    private static async Task<IReadOnlyList<ILoginError?>> TryWrongAsync(TestFixture fixture, string name, int times)
    {
        var testee = fixture.CreateTestee();
        var answers = new List<ILoginError?>();
        for (var i = 0; i < times; i++)
        {
            var result = await testee.LoginAsync(name, "wrong passphrase", CancellationToken.None);
            answers.Add(result.IsSuccess ? null : result.Error());
        }

        return answers;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task LoginAsync_TenWrongTries_AnswerPlainThenTriesLeftThenTheWait(string name)
    {
        var fixture = new SignInSequence().Fixture;

        var answers = await TryWrongAsync(fixture, name, times: 10);

        answers.Should().Equal(
            new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(),
            new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(),
            new InvalidCredentials(2), new InvalidCredentials(1), new SignInCooldown(300));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task LoginAsync_InACooldown_RefusesEvenTheRightPassphraseWithTheTimeLeft(string name)
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, name, times: 10);
        fixture.Advance(Duration.FromMilliseconds(60_500));
        fixture.Users.ClearReceivedCalls();
        fixture.Hashing.ClearReceivedCalls();

        var result = await fixture.CreateTestee().LoginAsync(name, RightPassphrase, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new SignInCooldown(240));
            _ = fixture.Users.DidNotReceive().FindByCredentialAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
            fixture.Hashing.DidNotReceive().Verify(Arg.Any<string>(), Arg.Any<string?>());
        });
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task LoginAsync_AfterTheCooldown_GivesTenNewTries(string name)
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, name, times: 10);
        fixture.Advance(Duration.FromMinutes(5));

        var answers = await TryWrongAsync(fixture, name, times: 8);

        answers.Should().Equal(
            new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(),
            new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(), new InvalidCredentials(2));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task LoginAsync_TriesOfOneSpelling_CountForEveryCaseAndPaddingOfTheName(string name)
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, $" {name.ToUpperInvariant()} ", times: 9);

        var answers = await TryWrongAsync(fixture, name, times: 1);

        answers.Should().Equal(new SignInCooldown(300));
    }

    [Fact]
    public async Task LoginAsync_AUsernameAndItsEmail_AreCountedApart()
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, "mira", times: 10);

        var answers = await TryWrongAsync(fixture, "mira@example.com", times: 1);

        answers.Should().Equal(new InvalidCredentials());
    }

    [Fact]
    public async Task LoginAsync_TheRightPassphraseOnTheTenthTry_SignsIn()
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, "mira", times: 9);

        var result = await fixture.CreateTestee().LoginAsync("mira", RightPassphrase, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task LoginAsync_ASuccess_StartsTheCountAgain()
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, "mira", times: 9);
        await fixture.CreateTestee().LoginAsync("MIRA", RightPassphrase, CancellationToken.None);

        var answers = await TryWrongAsync(fixture, "mira", times: 8);

        answers.Skip(6).Should().Equal(new InvalidCredentials(), new InvalidCredentials(2));
    }

    [Fact]
    public async Task LoginAsync_TheRightPassphraseOfADisabledAccount_CountsWithoutClearing()
    {
        var fixture = new SignInSequence(disabled: true).Fixture;
        await TryWrongAsync(fixture, "mira", times: 8);
        var disabled = await fixture.CreateTestee().LoginAsync("mira", RightPassphrase, CancellationToken.None);

        var answers = await TryWrongAsync(fixture, "mira", times: 1);

        Assert.Multiple(() =>
        {
            disabled.Error().Should().Be(new AccountDisabled());
            answers.Should().Equal(new SignInCooldown(300));
        });
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task LoginAsync_TriesPastTheLimit_KeepTheCooldownsEnd(string name)
    {
        var fixture = new SignInSequence().Fixture;
        await TryWrongAsync(fixture, name, times: 10);
        fixture.Advance(Duration.FromMinutes(1));
        await TryWrongAsync(fixture, name, times: 5);
        fixture.Advance(Duration.FromMinutes(1));

        var answers = await TryWrongAsync(fixture, name, times: 1);

        answers.Should().Equal(new SignInCooldown(180));
    }

    [Fact]
    public async Task RefreshAsync_InACooldown_StillRenews()
    {
        ServiceResult<AuthTokens, IRefreshError> renewed = new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), TestUsers.New());
        var fixture = new SignInSequence().Fixture.WithTokenRefresh("raw_token", renewed);
        await TryWrongAsync(fixture, "mira", times: 10);

        var result = await fixture.CreateTestee().RefreshAsync("raw_token", CancellationToken.None);

        result.Should().BeSameAs(renewed);
    }

    // ==========================================================================
    // RefreshAsync / RevokeAsync — thin delegation to ITokenService
    // ==========================================================================

    [Fact]
    public async Task RefreshAsync_DelegatesToTokenService_ReturnsItsResult()
    {
        ServiceResult<AuthTokens, IRefreshError> expected = new AuthTokens("acc", "ref", TimeSpan.FromMinutes(15), TestUsers.New());
        var fixture = new TestFixture()
            .WithTokenRefresh("raw_token", expected);
        var testee = fixture.CreateTestee();

        var result = await testee.RefreshAsync("raw_token", CancellationToken.None);

        result.Should().BeSameAs(expected);
    }

    // ==========================================================================
    // SignOutAsync
    // ==========================================================================

    [Fact]
    public async Task SignOutAsync_RenewsTheStampAndEndsTheCallersSessionUnderTheLock()
    {
        var fixture = new TestFixture().WithUserById(UserId, TestUsers.New(id: UserId));
        fixture.GuidFactory.NewGuid().Returns(NewStamp);
        var revokedUnderTheLock = new List<bool>();
        fixture.TokenService.When(t => t.RevokeAsync(UserId, "raw_token", Arg.Any<CancellationToken>()))
            .Do(_ => revokedUnderTheLock.Add(fixture.Lock.Held));

        await fixture.CreateTestee().SignOutAsync(UserId, "raw_token", CancellationToken.None);

        Assert.Multiple(() =>
        {
            fixture.Lock.Locked.Should().Equal(UserId);
            fixture.Lock.Renewals.Should().Equal(NewStamp);
            revokedUnderTheLock.Should().Equal(true);
            fixture.Lock.Saved.Should().Be(1);
        });
    }

    [Fact]
    public async Task SignOutAsync_NoRefreshToken_RenewsTheStampAndRevokesNothing()
    {
        var fixture = new TestFixture().WithUserById(UserId, TestUsers.New(id: UserId));
        fixture.GuidFactory.NewGuid().Returns(NewStamp);

        await fixture.CreateTestee().SignOutAsync(UserId, null, CancellationToken.None);

        fixture.Lock.Renewals.Should().Equal(NewStamp);
        await fixture.TokenService.DidNotReceive().RevokeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignOutAsync_UserGone_StillRevokesTheToken()
    {
        var fixture = new TestFixture().WithUserById(UserId, null);

        await fixture.CreateTestee().SignOutAsync(UserId, "raw_token", CancellationToken.None);

        fixture.Lock.Renewals.Should().BeEmpty();
        await fixture.TokenService.Received(1).RevokeAsync(UserId, "raw_token", Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // ChangePasswordAsync
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_NullToken_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.ChangePasswordAsync(null!, "current_password", "new_password", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("token");
    }

    [Fact]
    public async Task ChangePasswordAsync_DisabledAccount_ReturnsAccountDisabledWithoutLocking()
    {
        var user = TestUsers.New(id: UserId, passwordHash: "stored_hash", isDisabled: true);
        var fixture = new TestFixture().WithUserById(UserId, user).WithPasswordValid();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "current_password", "new_password", CancellationToken.None);

        result.Error().Should().Be(new AccountDisabled());
        fixture.Lock.Locked.Should().BeEmpty();
        fixture.Hashing.DidNotReceive().Hash(Arg.Any<string>());
    }

    [Fact]
    public async Task ChangePasswordAsync_DisabledAccountWrongPassword_ReturnsCurrentPasswordWrong()
    {
        var user = TestUsers.New(id: UserId, passwordHash: "stored_hash", isDisabled: true);
        var fixture = new TestFixture().WithUserById(UserId, user);

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "wrong_password", "new_password", CancellationToken.None);

        result.Error().Should().Be(new CurrentPasswordWrong());
    }

    [Fact]
    public async Task ChangePasswordAsync_TokenStampNoLongerCurrent_ReturnsAccessTokenStaleWithoutLocking()
    {
        var user = TestUsers.New(id: UserId, passwordHash: "stored_hash", securityStamp: OtherStamp);
        var fixture = new TestFixture().WithUserById(UserId, user).WithPasswordValid();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "current_password", "new_password", CancellationToken.None);

        result.Error().Should().Be(new AccessTokenStale());
        fixture.Lock.Locked.Should().BeEmpty();
        fixture.Hashing.DidNotReceive().Hash(Arg.Any<string>());
    }

    [Fact]
    public async Task ChangePasswordAsync_RenewedBeforeTheLock_ReturnsAccessTokenStaleAndChangesNothing()
    {
        var locked = TestUsers.New(id: UserId, passwordHash: "stored_hash", securityStamp: OtherStamp);
        var fixture = new TestFixture()
            .WithUserById(UserId, TestUsers.New(id: UserId, passwordHash: "stored_hash"))
            .WithLockedUser(locked)
            .WithPasswordValid();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "current_password", "new_password", CancellationToken.None);

        result.Error().Should().Be(new AccessTokenStale());
        ShouldHaveChangedNothing(fixture, locked);
    }

    [Fact]
    public async Task ChangePasswordAsync_DeletedBeforeTheLock_ReturnsAccessTokenStale()
    {
        var fixture = new TestFixture()
            .WithUserById(UserId, TestUsers.New(id: UserId, passwordHash: "stored_hash"))
            .WithLockedUser(null)
            .WithPasswordValid();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "current_password", "new_password", CancellationToken.None);

        result.Error().Should().Be(new AccessTokenStale());
        fixture.Lock.Renewals.Should().BeEmpty();
        await fixture.TokenService.DidNotReceive().IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>());
    }

    private static void ShouldHaveChangedNothing(TestFixture fixture, User locked)
    {
        locked.PasswordHash.Should().Be("stored_hash");
        fixture.Lock.Renewals.Should().BeEmpty();
        _ = fixture.TokenService.DidNotReceive().IssueAsync(Arg.Any<User>(), Arg.Any<CancellationToken>());
        _ = fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_ChangesTheLockedUserAndIssuesTheSessionAfterTheRenewal()
    {
        var locked = TestUsers.New(id: UserId, passwordHash: "stored_hash", mustChangePassword: true);
        var fixture = new TestFixture()
            .WithUserById(UserId, TestUsers.New(id: UserId, passwordHash: "stored_hash", mustChangePassword: true))
            .WithLockedUser(locked)
            .WithSlowWorkOutsideTheLock();
        fixture.GuidFactory.NewGuid().Returns(NewStamp);
        var renewalsAtIssue = new List<Guid>();
        fixture.TokenService.IssueAsync(Arg.Do<User>(_ => renewalsAtIssue.AddRange(fixture.Lock.Renewals)), Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access_token", "refresh_token", TimeSpan.FromMinutes(15), locked));

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeTrue();
            (locked.PasswordHash, locked.MustChangePassword).Should().Be(("hashed_value", false));
            fixture.Lock.Locked.Should().Equal(UserId);
            renewalsAtIssue.Should().Equal(NewStamp);
            fixture.Lock.Saved.Should().Be(1);
        });
        await fixture.TokenService.Received(1).IssueAsync(locked, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_NullCurrentPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.ChangePasswordAsync(Token(Guid.Empty), null!, "new_password", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("currentPassword");
    }

    [Fact]
    public async Task ChangePasswordAsync_NullNewPassword_ThrowsArgumentNullException()
    {
        var testee = new TestFixture().CreateTestee();

        var act = async () => await testee.ChangePasswordAsync(Token(Guid.Empty), "current_password", null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("newPassword");
    }

    [Fact]
    public async Task ChangePasswordAsync_UserNotFound_ReturnsCurrentPasswordWrongWithoutAHash()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var fixture = new TestFixture().WithUserById(userId, null);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(Token(userId), "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeFalse();
            result.Error().Should().Be(new CurrentPasswordWrong());
            fixture.PasswordHasher.Reservations.Should().Be(0);
        });
    }

    // ==========================================================================
    // ChangePasswordAsync: a wrong current password counts toward the username's sign-in tries
    // ==========================================================================

    private static readonly Guid MiraId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>A sign-in sequence where mira is also the signed-in user changing her password.</summary>
    private static TestFixture SignedInMira()
    {
        var sequence = new SignInSequence();
        return sequence.Fixture.WithUserById(MiraId, sequence.Mira);
    }

    private static async Task<IReadOnlyList<IChangePasswordError?>> ChangeWrongAsync(TestFixture fixture, int times)
    {
        var testee = fixture.CreateTestee();
        var answers = new List<IChangePasswordError?>();
        for (var i = 0; i < times; i++)
        {
            var result = await testee.ChangePasswordAsync(Token(MiraId), "wrong passphrase", "new passphrase", CancellationToken.None);
            answers.Add(result.IsSuccess ? null : result.Error());
        }

        return answers;
    }

    [Fact]
    public async Task ChangePasswordAsync_TenWrongCurrentPasswords_AnswerPlainThenTriesLeftThenTheWait()
    {
        var fixture = SignedInMira();

        var answers = await ChangeWrongAsync(fixture, times: 10);

        answers.Should().Equal(
            new CurrentPasswordWrong(), new CurrentPasswordWrong(), new CurrentPasswordWrong(), new CurrentPasswordWrong(),
            new CurrentPasswordWrong(), new CurrentPasswordWrong(), new CurrentPasswordWrong(),
            new CurrentPasswordWrong(2), new CurrentPasswordWrong(1), new SignInCooldown(300));
    }

    [Fact]
    public async Task ChangePasswordAsync_InACooldown_RefusesEvenTheRightCurrentPasswordUnchecked()
    {
        var fixture = SignedInMira();
        await ChangeWrongAsync(fixture, times: 10);
        fixture.Advance(Duration.FromMinutes(1));
        fixture.Hashing.ClearReceivedCalls();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), RightPassphrase, "new passphrase", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new SignInCooldown(240));
            fixture.Hashing.DidNotReceive().Verify(Arg.Any<string>(), Arg.Any<string?>());
            fixture.Hashing.Received(1).Dispose();
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_AfterWrongSignInsWithTheUsername_SharesTheirCount()
    {
        var fixture = SignedInMira();
        await TryWrongAsync(fixture, "mira", times: 9);

        var answers = await ChangeWrongAsync(fixture, times: 1);

        answers.Should().Equal(new SignInCooldown(300));
    }

    [Fact]
    public async Task LoginAsync_AfterWrongCurrentPasswords_WaitsOutTheirCooldown()
    {
        var fixture = SignedInMira();
        await ChangeWrongAsync(fixture, times: 10);

        var result = await fixture.CreateTestee().LoginAsync("mira", RightPassphrase, CancellationToken.None);

        result.Error().Should().Be(new SignInCooldown(300));
    }

    [Fact]
    public async Task ChangePasswordAsync_TheRightCurrentPasswordWithARejectedNewOne_ClearsTheCount()
    {
        var fixture = SignedInMira().WithPasswordValidationError(new PasswordTooShort());
        await ChangeWrongAsync(fixture, times: 9);

        var rejected = await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), RightPassphrase, "short", CancellationToken.None);
        var answers = await TryWrongAsync(fixture, "mira", times: 8);

        Assert.Multiple(() =>
        {
            rejected.Error().Should().Be(new PasswordTooShort());
            answers.Skip(6).Should().Equal(new InvalidCredentials(), new InvalidCredentials(2));
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_TheCurrentPasswordAsTheNewOne_IsRefusedUncheckedAndChangesNothing()
    {
        var fixture = SignedInMira();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), RightPassphrase, RightPassphrase, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new PasswordUnchanged());
            fixture.Lock.Locked.Should().BeEmpty();
            fixture.PasswordHasher.Reservations.Should().Be(1);
            fixture.Hashing.DidNotReceive().Hash(Arg.Any<string>());
        });
        _ = fixture.Validator.DidNotReceive().ValidatePasswordAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_TheTemporaryPasswordAsTheNewOne_IsRefusedAndThePasswordMustStillChange()
    {
        var user = TestUsers.New(id: UserId, passwordHash: "stored_hash", mustChangePassword: true);
        var fixture = new TestFixture().WithUserById(UserId, user).WithPasswordValid();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(UserId), "temporary_password", "temporary_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new PasswordUnchanged());
            (user.PasswordHash, user.MustChangePassword).Should().Be(("stored_hash", true));
            fixture.Lock.Saved.Should().Be(0);
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_TheCurrentPasswordAsTheNewOne_CountsNoTry()
    {
        var fixture = SignedInMira();
        await ChangeWrongAsync(fixture, times: 9);

        var refused = await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), RightPassphrase, RightPassphrase, CancellationToken.None);
        var answers = await TryWrongAsync(fixture, "mira", times: 8);

        Assert.Multiple(() =>
        {
            refused.Error().Should().Be(new PasswordUnchanged());
            answers.Skip(6).Should().Equal(new InvalidCredentials(), new InvalidCredentials(2));
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_AWrongCurrentPasswordAsTheNewOne_IsAWrongCurrentPassword()
    {
        var fixture = SignedInMira();

        var result = await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), "wrong passphrase", "wrong passphrase", CancellationToken.None);

        result.Error().Should().Be(new CurrentPasswordWrong());
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_ChecksAndHashesUnderTwoReservationsAroundTheNewPasswordCheck()
    {
        var fixture = SignedInMira();

        await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), RightPassphrase, "new passphrase", CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Hashing.Verify(RightPassphrase, "mira hash");
            fixture.Hashing.Dispose();
            _ = fixture.Validator.ValidatePasswordAsync("new passphrase", Arg.Any<CancellationToken>());
            fixture.Hashing.Hash("new passphrase");
            fixture.Hashing.Dispose();
        });
        fixture.PasswordHasher.Reservations.Should().Be(2);
    }

    [Fact]
    public async Task ChangePasswordAsync_HashingBusy_CountsNothing()
    {
        var signInFailures = Substitute.For<ISignInFailures>();
        var fixture = SignedInMira().WithSignInFailures(signInFailures);
        fixture.PasswordHasher.Busy = true;

        var act = async () => await fixture.CreateTestee().ChangePasswordAsync(Token(MiraId), "wrong passphrase", "new passphrase", CancellationToken.None);

        await act.Should().ThrowAsync<PasswordHashingBusyException>();
        await signInFailures.DidNotReceive().RecordAsync(Arg.Any<string>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrentPassword_ReturnsCurrentPasswordWrong()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = TestUsers.New(id: userId, passwordHash: "stored_hash");
        var fixture = new TestFixture().WithUserById(userId, user);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(Token(userId), "wrong_password", "new_password", CancellationToken.None);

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
        var user = TestUsers.New(id: userId, passwordHash: "stored_hash");
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid()
            .WithPasswordValidationError(validationError);
        var testee = fixture.CreateTestee();

        var result = await testee.ChangePasswordAsync(Token(userId), "current_password", "weak", CancellationToken.None);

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
        var user = TestUsers.New(id: userId, passwordHash: "stored_hash", mustChangePassword: true);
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

        var result = await testee.ChangePasswordAsync(Token(userId), "current_password", "new_password", CancellationToken.None);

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
        var user = TestUsers.New(id: userId, passwordHash: "stored_hash", mustChangePassword: true);
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid();
        var testee = fixture.CreateTestee();

        await testee.ChangePasswordAsync(Token(userId), "current_password", "new_password", CancellationToken.None);

        Assert.Multiple(() =>
        {
            user.PasswordHash.Should().Be("hashed_value");
            user.MustChangePassword.Should().BeFalse();
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidPasswords_RevokesAllSessions()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = TestUsers.New(id: userId, passwordHash: "stored_hash");
        var fixture = new TestFixture()
            .WithUserById(userId, user)
            .WithPasswordValid();
        var testee = fixture.CreateTestee();

        var revokedUnderTheLock = new List<bool>();
        fixture.RefreshTokens.When(r => r.RevokeAllActiveByUserIdAsync(userId, Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
            .Do(_ => revokedUnderTheLock.Add(fixture.Lock.Held));

        await testee.ChangePasswordAsync(Token(userId), "current_password", "new_password", CancellationToken.None);

        revokedUnderTheLock.Should().Equal(true);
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
        fixture.Hashing.Received(1).Hash(temporaryPassword);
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
    public async Task AdminCreateUserAsync_Success_UserAddedWithANewSecurityStamp()
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.GuidFactory.NewGuid().Returns(UserId, NewStamp);
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());

        await fixture.CreateTestee().AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        capturedUser.Should().NotBeNull();
        capturedUser.Id.Should().Be(UserId);
        capturedUser.SecurityStamp.Should().Be(NewStamp);
    }

    [Fact]
    public async Task AdminCreateUserAsync_Success_UserAddedWithTheStoryAnimationsOn()
    {
        User? capturedUser = null;
        var fixture = new TestFixture();
        fixture.Users.When(r => r.Add(Arg.Any<User>())).Do(c => capturedUser = c.Arg<User>());
        var testee = fixture.CreateTestee();

        await testee.AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        capturedUser.Should().NotBeNull();
        capturedUser.StoryOpeningEnabled.Should().BeTrue();
        capturedUser.StoryReactionsEnabled.Should().BeTrue();
        capturedUser.StoryYearChangeEnabled.Should().BeTrue();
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
    public async Task AdminCreateUserAsync_Success_EndsTheReservationBeforeSaving()
    {
        var fixture = new TestFixture();

        await fixture.CreateTestee().AdminCreateUserAsync("alice", "alice@example.com", false, CancellationToken.None);

        Received.InOrder(() =>
        {
            fixture.Hashing.Hash(Arg.Any<string>());
            fixture.Hashing.Dispose();
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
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
