using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.API.Tests.Unit.Services.Admin;

public sealed class AdminUserServiceTests
{
    private static readonly Instant FixedNow = Instant.FromUtc(2026, 5, 12, 10, 0, 0);
    private static readonly Guid NewStamp = Guid.Parse("57a30000-0000-0000-0000-00000000000a");

    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IRefreshTokenRepository RefreshTokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public IPasswordResetService PasswordReset { get; } = Substitute.For<IPasswordResetService>();
        public IUserStopper Stopper { get; } = Substitute.For<IUserStopper>();
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        private readonly IClock _clock = Substitute.For<IClock>();

        public TestFixture()
        {
            _clock.GetCurrentInstant().Returns(FixedNow);
            GuidFactory.NewGuid().Returns(NewStamp);
        }

        public AccountLock Holding(User? user)
        {
            var accountLock = AccountLock.On<ServiceResult<User, IUpdateUserError>>(Users, user);
            RefreshTokens
                .When(t => t.RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
                .Do(_ => RevokedUnderTheLock = accountLock.Held);
            return accountLock;
        }

        public bool RevokedUnderTheLock { get; private set; }

        public AdminUserService CreateTestee() => new(Users, _clock, GuidFactory, RefreshTokens, PasswordReset, Stopper);
    }

    // ==========================================================================
    // GetAllAsync
    // ==========================================================================

    [Fact]
    public async Task GetAllAsync_ReturnsAllUsersFromRepository()
    {
        var fixture = new TestFixture();
        var expected = new List<User> { new() { SecurityStamp = Guid.Empty, Id = Guid.NewGuid() }, new() { SecurityStamp = Guid.Empty, Id = Guid.NewGuid() } };
        fixture.Users.GetAllAsync(Arg.Any<CancellationToken>()).Returns(expected);

        var result = await fixture.CreateTestee().GetAllAsync(CancellationToken.None);

        result.Should().BeSameAs(expected);
    }

    // ==========================================================================
    // GetByIdAsync
    // ==========================================================================

    [Fact]
    public async Task GetByIdAsync_UserFound_ReturnsUserWithAssetCount()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        var user = new User { SecurityStamp = Guid.Empty, Id = userId };
        fixture.Users.FindByIdWithConfigsAsync(userId, Arg.Any<CancellationToken>()).Returns(user);
        fixture.Users.CountAssetsAsync(userId, Arg.Any<CancellationToken>()).Returns(42);

        var result = await fixture.CreateTestee().GetByIdAsync(userId, CancellationToken.None);

        result.Should().Be(new AdminUserDetail(user, 42));
    }

    [Fact]
    public async Task GetByIdAsync_UserNotFound_ReturnsNull()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdWithConfigsAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await fixture.CreateTestee().GetByIdAsync(userId, CancellationToken.None);

        result.Should().BeNull();
    }

    // ==========================================================================
    // UpdateAsync
    // ==========================================================================

    [Fact]
    public async Task UpdateAsync_BothParamsNull_ReturnsUserWithoutRenewing()
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), StorageConfigs = [] };
        var accountLock = fixture.Holding(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: null, CancellationToken.None);

        result.Value().Should().BeSameAs(user);
        accountLock.Renewals.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_SelfModification_ReturnsCannotModifySelfWithoutLocking()
    {
        var id = Guid.NewGuid();
        var fixture = new TestFixture();
        var accountLock = fixture.Holding(new User { SecurityStamp = Guid.Empty, Id = id });

        var result = await fixture.CreateTestee().UpdateAsync(id, id, isAdmin: false, isDisabled: null, CancellationToken.None);

        result.Error().Should().Be(new CannotModifySelf());
        accountLock.Locked.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_UserNotFound_ReturnsUserNotFound()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        var accountLock = fixture.Holding(null);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), targetId, isAdmin: true, isDisabled: null, CancellationToken.None);

        result.Error().Should().Be(new UserNotFound());
        accountLock.Locked.Should().Equal(targetId);
    }

    [Fact]
    public async Task UpdateAsync_SetIsAdmin_ChangesTheLockedUserAndReturnsIt()
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsAdmin = false, StorageConfigs = [] };
        var accountLock = fixture.Holding(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: true, isDisabled: null, CancellationToken.None);

        result.Value().Should().BeSameAs(user);
        user.IsAdmin.Should().BeTrue();
        accountLock.Locked.Should().Equal(user.Id);
        accountLock.Saved.Should().Be(1);
    }

    [Fact]
    public async Task UpdateAsync_SetIsDisabledTrue_RevokesSessionsUnderTheLock()
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsDisabled = false, StorageConfigs = [] };
        fixture.Holding(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: true, CancellationToken.None);

        await fixture.RefreshTokens.Received(1).RevokeAllActiveByUserIdAsync(user.Id, FixedNow, Arg.Any<CancellationToken>());
        fixture.RevokedUnderTheLock.Should().BeTrue("the revocation commits or rolls back with the user's change");
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(null, true)]
    [InlineData(true, true)]
    public async Task UpdateAsync_ValuesItAlreadyHas_ChangesNothing(bool? isAdmin, bool? isDisabled)
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsAdmin = true, IsDisabled = true, StorageConfigs = [] };
        var accountLock = fixture.Holding(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin, isDisabled, CancellationToken.None);

        result.Value().Should().BeSameAs(user);
        accountLock.Renewals.Should().BeEmpty();
        await fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false, true, null)]
    [InlineData(true, false, false, null)]
    [InlineData(false, false, null, true)]
    [InlineData(false, true, null, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, true, true)]
    public async Task UpdateAsync_ChangesAdminOrDisabled_RenewsTheStamp(
        bool wasAdmin, bool wasDisabled, bool? isAdmin, bool? isDisabled)
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsAdmin = wasAdmin, IsDisabled = wasDisabled, StorageConfigs = [] };
        var accountLock = fixture.Holding(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin, isDisabled, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Value().IsAdmin.Should().Be(isAdmin ?? wasAdmin);
            result.Value().IsDisabled.Should().Be(isDisabled ?? wasDisabled);
            accountLock.Renewals.Should().Equal(NewStamp);
        });
    }

    [Fact]
    public async Task UpdateAsync_DemotesADisabledUser_DoesNotRevokeSessions()
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsAdmin = true, IsDisabled = true, StorageConfigs = [] };
        fixture.Holding(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: false, isDisabled: true, CancellationToken.None);

        await fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SetIsDisabledFalse_DoesNotRevokeSessions()
    {
        var fixture = new TestFixture();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), IsDisabled = true, StorageConfigs = [] };
        fixture.Holding(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: false, CancellationToken.None);

        user.IsDisabled.Should().BeFalse();
        await fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // DeleteAsync
    // ==========================================================================

    [Fact]
    public async Task DeleteAsync_SelfDeletion_ReturnsCannotModifySelfAndStopsNothing()
    {
        var id = Guid.NewGuid();
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().DeleteAsync(id, id, CancellationToken.None);

        result.Should().Be(new CannotModifySelf());
        await fixture.Stopper.DidNotReceive().StopUserAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_UserNotFound_ReturnsUserNotFound()
        => (await DeleteWithOutcomeAsync(UserStopOutcome.NotFound)).Should().Be(new UserNotFound());

    [Fact]
    public async Task DeleteAsync_WorkStillRunning_ReturnsUserWorkRunning()
        => (await DeleteWithOutcomeAsync(UserStopOutcome.Stopping)).Should().Be(new UserWorkRunning());

    [Fact]
    public async Task DeleteAsync_UserDeleted_ReturnsNoError()
        => (await DeleteWithOutcomeAsync(UserStopOutcome.Deleted)).Should().BeNull();

    private static Task<IDeleteUserError?> DeleteWithOutcomeAsync(UserStopOutcome outcome)
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.Stopper.StopUserAsync(targetId, Arg.Any<CancellationToken>()).Returns(outcome);

        return fixture.CreateTestee().DeleteAsync(Guid.NewGuid(), targetId, TestContext.Current.CancellationToken);
    }

    // ==========================================================================
    // ResetPasswordAsync
    // ==========================================================================

    [Fact]
    public async Task ResetPasswordAsync_OwnAccount_ReturnsCannotModifySelfAndResetsNothing()
    {
        var id = Guid.NewGuid();
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().ResetPasswordAsync(id, id, CancellationToken.None);

        result.Error().Should().Be(new CannotModifySelf());
        await fixture.PasswordReset.DidNotReceive().ResetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetPasswordAsync_UnknownUser_ReturnsUserNotFound()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.PasswordReset.ResetAsync(targetId, Arg.Any<CancellationToken>()).Returns((string?)null);

        var result = await fixture.CreateTestee().ResetPasswordAsync(Guid.NewGuid(), targetId, CancellationToken.None);

        result.Error().Should().Be(new UserNotFound());
    }

    [Fact]
    public async Task ResetPasswordAsync_AnotherUser_ReturnsTheirTemporaryPassword()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.PasswordReset.ResetAsync(targetId, Arg.Any<CancellationToken>()).Returns("meteor-dragon-slash");

        var result = await fixture.CreateTestee().ResetPasswordAsync(Guid.NewGuid(), targetId, CancellationToken.None);

        result.Value().Should().Be("meteor-dragon-slash");
    }
}
