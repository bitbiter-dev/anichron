using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.EntityFrameworkCore;
using NSubstitute.ExceptionExtensions;

namespace Anichron.API.Tests.Unit.Services;

public sealed class AdminUserServiceTests
{
    private static readonly Instant FixedNow = Instant.FromUtc(2026, 5, 12, 10, 0, 0);
    private static readonly Guid NewStamp = Guid.Parse("57a30000-0000-0000-0000-00000000000a");

    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IRefreshTokenRepository RefreshTokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public IPasswordResetService PasswordReset { get; } = Substitute.For<IPasswordResetService>();
        public IUserStopper Stopper { get; } = Substitute.For<IUserStopper>();
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        private readonly IClock _clock = Substitute.For<IClock>();

        // Record whether each write ran *while the transaction lambda was executing*, not merely
        // that a transaction was opened somewhere: `Received().ExecuteInTransactionAsync(...)`
        // alone would also pass on code that opened a transaction and wrote outside it.
        public bool RevokedInsideTransaction { get; private set; }
        public bool SavedInsideTransaction { get; private set; }
        private bool insideTransaction;

        public TestFixture()
        {
            _clock.GetCurrentInstant().Returns(FixedNow);
            GuidFactory.NewGuid().Returns(NewStamp);

            // The non-generic Func<Task> overload — the one AdminUserService uses. NSubstitute
            // stubs per overload, so stubbing Func<Task<T>> here would leave the lambda
            // silently un-invoked.
            UnitOfWork
                .ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
                .Returns(async callInfo =>
                {
                    insideTransaction = true;
                    try
                    {
                        await callInfo.Arg<Func<Task>>()();
                    }
                    finally
                    {
                        insideTransaction = false;
                    }
                });

            RefreshTokens
                .When(t => t.RevokeAllActiveByUserIdAsync(
                    Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>()))
                .Do(_ => RevokedInsideTransaction = insideTransaction);

            UnitOfWork
                .When(u => u.SaveChangesAsync(Arg.Any<CancellationToken>()))
                .Do(_ => SavedInsideTransaction = insideTransaction);
        }

        public AdminUserService CreateTestee() => new(Users, UnitOfWork, _clock, GuidFactory, RefreshTokens, PasswordReset, Stopper);
    }

    // ==========================================================================
    // GetAllAsync
    // ==========================================================================

    [Fact]
    public async Task GetAllAsync_ReturnsAllUsersFromRepository()
    {
        var fixture = new TestFixture();
        var expected = new List<User> { new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid() } };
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
        var user = new User { Id = userId };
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
    public async Task UpdateAsync_BothParamsNull_ReturnsUserWithoutSaving()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value().Should().BeSameAs(user);
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        // Nothing is written, so opening a transaction would be cost without purpose.
        await fixture.UnitOfWork.DidNotReceive().ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SelfModification_ReturnsCannotModifySelf()
    {
        var id = Guid.NewGuid();
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().UpdateAsync(id, id, isAdmin: false, isDisabled: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new CannotModifySelf());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_UserNotFound_ReturnsUserNotFound()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.Users.FindByIdWithConfigsAsync(targetId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), targetId, isAdmin: true, isDisabled: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new UserNotFound());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.DidNotReceive().ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SetIsAdmin_UpdatesUserAndReturnsUpdatedUser()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsAdmin = false, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: true, isDisabled: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value().IsAdmin.Should().BeTrue();
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SetIsDisabledTrue_RevokesSessionsAndSaves()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsDisabled = false, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: true, CancellationToken.None);

        await fixture.RefreshTokens.Received(1).RevokeAllActiveByUserIdAsync(user.Id, FixedNow, Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
        fixture.RevokedInsideTransaction.Should().BeTrue(
            "revoking sessions outside the transaction cannot be rolled back when the save fails");
        fixture.SavedInsideTransaction.Should().BeTrue(
            "the user mutation must commit atomically with the revocation");
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(null, true)]
    [InlineData(true, true)]
    public async Task UpdateAsync_ValuesItAlreadyHas_ChangesNothing(bool? isAdmin, bool? isDisabled)
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsAdmin = true, IsDisabled = true, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin, isDisabled, CancellationToken.None);

        result.Value().Should().BeSameAs(user);
        user.SecurityStamp.Should().Be(Guid.Empty);
        await fixture.UnitOfWork.DidNotReceive().ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false, true, null)]
    [InlineData(true, false, false, null)]
    [InlineData(false, false, null, true)]
    [InlineData(false, true, null, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, true, true)]
    public async Task UpdateAsync_ChangesAdminOrDisabled_RenewsTheStampInTheSave(
        bool wasAdmin, bool wasDisabled, bool? isAdmin, bool? isDisabled)
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsAdmin = wasAdmin, IsDisabled = wasDisabled, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var stampsSaved = new List<Guid>();
        fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            stampsSaved.Add(user.SecurityStamp);
            return 1;
        });

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin, isDisabled, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Value().IsAdmin.Should().Be(isAdmin ?? wasAdmin);
            result.Value().IsDisabled.Should().Be(isDisabled ?? wasDisabled);
            stampsSaved.Should().Equal(NewStamp);
        });
    }

    [Fact]
    public async Task UpdateAsync_DemotesADisabledUser_DoesNotRevokeSessions()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsAdmin = true, IsDisabled = true, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: false, isDisabled: true, CancellationToken.None);

        await fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SaveLosesToAConcurrentChange_ReappliesOnceToTheReloadedUser()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        var stale = new User { Id = targetId, IsAdmin = true, StorageConfigs = [] };
        var reloaded = new User { Id = targetId, IsAdmin = true, IsDisabled = true, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(targetId, Arg.Any<CancellationToken>()).Returns(stale, reloaded);
        fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => throw new DbUpdateConcurrencyException(), _ => 1);

        var result = await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), targetId, isAdmin: false, isDisabled: null, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Value().Should().BeSameAs(reloaded);
            reloaded.IsAdmin.Should().BeFalse();
            reloaded.IsDisabled.Should().BeTrue();
            reloaded.SecurityStamp.Should().Be(NewStamp);
        });
        Received.InOrder(() =>
        {
            _ = fixture.Users.FindByIdWithConfigsAsync(targetId, Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            fixture.UnitOfWork.DiscardTracked();
            _ = fixture.Users.FindByIdWithConfigsAsync(targetId, Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>());
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task UpdateAsync_SaveLosesTwice_Throws()
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.Users.FindByIdWithConfigsAsync(targetId, Arg.Any<CancellationToken>())
            .Returns(_ => new User { Id = targetId, StorageConfigs = [] });
        fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns<int>(_ => throw new DbUpdateConcurrencyException());

        var act = () => fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), targetId, isAdmin: true, isDisabled: null, CancellationToken.None);

        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
        await fixture.UnitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_SetIsDisabledFalse_DoesNotRevokeSessionsButSaves()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsDisabled = true, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        await fixture.CreateTestee().UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: false, CancellationToken.None);

        await fixture.RefreshTokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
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

    private static async Task<IDeleteUserError?> DeleteWithOutcomeAsync(UserStopOutcome outcome)
    {
        var fixture = new TestFixture();
        var targetId = Guid.NewGuid();
        fixture.Stopper.StopUserAsync(targetId, Arg.Any<CancellationToken>()).Returns(outcome);

        var result = await fixture.CreateTestee().DeleteAsync(Guid.NewGuid(), targetId, TestContext.Current.CancellationToken);

        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        return result;
    }

    // ==========================================================================
    // Transactional integrity — issue #172
    //
    // Revoking sessions uses ExecuteUpdateAsync, which bypasses the change tracker and issues
    // SQL immediately. Untransacted, a failing SaveChangesAsync therefore leaves the sessions
    // revoked and the user mutation lost: an admin "disables" an account, the save fails, and
    // the account is still enabled while its sessions are gone.
    // ==========================================================================

    [Fact]
    public async Task UpdateAsync_SaveThrows_TheRevocationRanInsideTheFailedTransaction()
    {
        var fixture = new TestFixture();
        var user = new User { Id = Guid.NewGuid(), IsDisabled = false, StorageConfigs = [] };
        fixture.Users.FindByIdWithConfigsAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        fixture.UnitOfWork
            .SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("constraint violation"));

        var act = async () => await fixture.CreateTestee()
            .UpdateAsync(Guid.NewGuid(), user.Id, isAdmin: null, isDisabled: true, CancellationToken.None);

        // The throw propagating is not the interesting part — it did that before the fix too.
        // What matters is that BOTH writes sat inside the transaction that failed, so the
        // rollback covers them.
        await act.Should().ThrowAsync<InvalidOperationException>();
        fixture.RevokedInsideTransaction.Should().BeTrue(
            "otherwise the sessions stay revoked while the user mutation is lost — the #172 defect");
        fixture.SavedInsideTransaction.Should().BeTrue(
            "the save that failed must itself have been inside the transaction");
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
