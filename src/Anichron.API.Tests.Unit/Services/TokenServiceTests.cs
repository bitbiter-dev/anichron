using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Domain;
using Anichron.Testing.Time;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace Anichron.API.Tests.Unit.Services;

public sealed class TokenServiceTests : IAsyncDisposable
{
    private static readonly Instant FixedNow = Instant.FromUtc(2026, 1, 1, 12, 0, 0);
    private static readonly Guid NewTokenId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid SuccessorId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid OwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly string ValidRawToken = Convert.ToBase64String(new byte[64]);
    private const string ValidRawTokenHash = "9aX9QtFqIDAnmO9u0wmXm0MAPSMg2fDo6pgxqSdZ+0s=";

    private readonly Timeline timeline = new();

    public TokenServiceTests() => timeline.Clock.SetUtcNow(FixedNow.ToDateTimeOffset());

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private sealed class TestFixture
    {
        public IRefreshTokenRepository Tokens { get; } = Substitute.For<IRefreshTokenRepository>();
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public AccountLock Lock { get; private set; }
        public List<RefreshToken> Added { get; } = [];
        public List<string> WrittenOutsideTheLock { get; } = [];
        private readonly IClock _clock = Substitute.For<IClock>();
        private readonly IGuidFactory _guidFactory = Substitute.For<IGuidFactory>();
        private readonly IJwtFactory _jwtFactory = Substitute.For<IJwtFactory>();

        public TestFixture(Timeline? timeline = null)
        {
            if (timeline is null)
                _clock.GetCurrentInstant().Returns(FixedNow);
            else
                _clock.GetCurrentInstant().Returns(_ => Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow()));
            _guidFactory.NewGuid().Returns(NewTokenId);
            _jwtFactory.Create(Arg.Any<User>()).Returns("access_token");
            Lock = AccountLock.On<ServiceResult<AuthTokens, IRefreshError>>(Users, (User?)null);
            Tokens.When(t => t.Add(Arg.Any<RefreshToken>())).Do(call => Added.Add(call.Arg<RefreshToken>()));
        }

        public TestFixture WithToken(RefreshToken token) => WithToken(token, token.User);

        public TestFixture WithToken(RefreshToken? token, User? locked)
        {
            Tokens.FindUserIdByHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(OwnerId);
            Tokens.FindByHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(token);
            Lock = AccountLock.On<ServiceResult<AuthTokens, IRefreshError>>(Users, locked);
            return this;
        }

        public TestFixture RecordingWritesOutsideTheLock()
        {
            Tokens.When(t => t.FindByHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())).Do(_ => Note("read"));
            Tokens.When(t => t.Add(Arg.Any<RefreshToken>())).Do(_ => Note("add"));
            Tokens.When(t => t.RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>())).Do(_ => Note("revoke all"));
            return this;
        }

        private void Note(string write)
        {
            if (!Lock.Held)
                WrittenOutsideTheLock.Add(write);
        }

        public TokenService CreateTestee() => new(
            Users, Tokens, _clock, _guidFactory,
            Options.Create(new JwtSettings { AccessTokenMinutes = 20, RefreshTokenDays = 30 }),
            _jwtFactory);
    }

    public enum Successor
    {
        Active = 0,
        Ended = 1,
        RotatedOn = 2,
    }

    private static RefreshToken ActiveToken(User user) => new()
    {
        Id = Guid.NewGuid(),
        UserId = user.Id,
        TokenHash = "any",
        CreatedAt = FixedNow,
        ExpiresAt = FixedNow + Duration.FromDays(30),
        User = user,
    };

    private static RefreshToken RotatedToken(User user, Instant rotatedAt, Successor successor = Successor.Active)
    {
        var token = ActiveToken(user);
        token.RevokedAt = rotatedAt;
        token.ReplacedBy = ActiveToken(user);
        token.ReplacedBy.Id = SuccessorId;
        token.ReplacedBy.CreatedAt = rotatedAt;
        token.ReplacedBy.RevokedAt = successor == Successor.Active ? null : rotatedAt + Duration.FromSeconds(1);
        token.ReplacedBy.ReplacedById = successor == Successor.RotatedOn ? Guid.Parse("00000000-0000-0000-0000-000000000003") : null;
        token.ReplacedById = SuccessorId;
        return token;
    }

    // ==========================================================================
    // Issue
    // ==========================================================================

    [Fact]
    public async Task IssueAsync_ValidUser_ReturnsAccessTokenFromJwtFactory()
    {
        var user = TestUsers.New(id: Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var testee = new TestFixture().CreateTestee();

        var result = await testee.IssueAsync(user, CancellationToken.None);

        result.AccessToken.Should().Be("access_token");
    }

    [Fact]
    public async Task IssueAsync_ValidUser_ReturnsTheSessionForThatUserWithTheAccessTokenLifetimeInSeconds()
    {
        var user = TestUsers.New(id: Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var testee = new TestFixture().CreateTestee();

        var result = await testee.IssueAsync(user, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(20));
            result.User.Should().BeSameAs(user);
        });
    }

    [Fact]
    public async Task IssueAsync_ValidUser_AddsRefreshTokenWithCorrectProperties()
    {
        var user = TestUsers.New(id: Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.IssueAsync(user, CancellationToken.None);

        var captured = fixture.Added.Should().ContainSingle().Which;
        Assert.Multiple(() =>
        {
            captured.UserId.Should().Be(user.Id);
            captured.Id.Should().Be(Guid.Parse("00000000-0000-0000-0000-000000000001"));
            captured.CreatedAt.Should().Be(FixedNow);
            captured.ExpiresAt.Should().Be(FixedNow + Duration.FromDays(30));
        });
    }

    [Fact]
    public async Task IssueAsync_ValidUser_StoredHashMatchesSha256OfRawToken()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        var tokens = await testee.IssueAsync(TestUsers.New(), CancellationToken.None);

        var expectedHash = Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(tokens.RefreshToken)));
        fixture.Added.Should().ContainSingle().Which.TokenHash.Should().Be(expectedHash);
    }

    [Fact]
    public async Task IssueAsync_ValidUser_StagesTheRefreshToken()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.IssueAsync(TestUsers.New(), CancellationToken.None);

        fixture.Tokens.Received(1).Add(Arg.Any<RefreshToken>());
    }

    // ==========================================================================
    // RefreshAsync
    // ==========================================================================

    private static User Owner(bool isDisabled = false) => TestUsers.New(id: OwnerId, isDisabled: isDisabled);

    private static Task NoSessionEndedAsync(TestFixture fixture)
        => fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());

    [Fact]
    public async Task RefreshAsync_TokenNotFound_ReturnsTokenInvalidWithoutLockingAnyone()
    {
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Lock.Locked.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_LooksUpTheSha256OfTheDecodedTokenBeforeAndUnderTheLock()
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner()));

        await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        await fixture.Tokens.Received(1).FindUserIdByHashAsync(ValidRawTokenHash, Arg.Any<CancellationToken>());
        await fixture.Tokens.Received(1).FindByHashAsync(ValidRawTokenHash, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("YWJj=")]
    public async Task RefreshAsync_TokenNotBase64_ReturnsTokenInvalidWithoutLookingItUp(string rawToken)
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner()));

        var result = await fixture.CreateTestee().RefreshAsync(rawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Tokens.ReceivedCalls().Should().BeEmpty();
            fixture.Lock.Locked.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_ValidToken_ReadsAndRotatesItUnderItsUsersLock()
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner())).RecordingWritesOutsideTheLock();

        await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            fixture.Lock.Locked.Should().Equal(OwnerId);
            fixture.Lock.Saved.Should().Be(1);
            fixture.Added.Should().ContainSingle();
            fixture.WrittenOutsideTheLock.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_ReplayedToken_EndsEverySessionUnderItsUsersLock()
    {
        var fixture = new TestFixture().WithToken(RotatedToken(Owner(), FixedNow - Duration.FromMinutes(5))).RecordingWritesOutsideTheLock();

        await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        await fixture.Tokens.Received(1).RevokeAllActiveByUserIdAsync(OwnerId, FixedNow, Arg.Any<CancellationToken>());
        fixture.WrittenOutsideTheLock.Should().BeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_UserGoneUnderTheLock_ReturnsTokenInvalidAndStoresNothing()
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner()), locked: null);

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Added.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_TokenGoneUnderTheLock_ReturnsTokenInvalidAndStoresNothing()
    {
        var fixture = new TestFixture().WithToken(null, Owner());

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Added.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_TokenRevokedWithoutASuccessor_ReturnsTokenInvalidAndLeavesTheOtherSessions()
    {
        var token = ActiveToken(Owner());
        token.RevokedAt = FixedNow - Duration.FromSeconds(1);
        var fixture = new TestFixture().WithToken(token);

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        result.Error().Should().Be(new RefreshTokenInvalid());
        fixture.Added.Should().BeEmpty();
        await NoSessionEndedAsync(fixture);
    }

    [Fact]
    public async Task RefreshAsync_ExpiredToken_ReturnsTokenInvalid()
    {
        var token = ActiveToken(Owner());
        token.ExpiresAt = FixedNow - Duration.FromSeconds(1);
        var fixture = new TestFixture().WithToken(token);

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Added.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_TokenExpiringExactlyNow_ReturnsTokenInvalid()
    {
        var token = ActiveToken(Owner());
        token.ExpiresAt = FixedNow;
        var fixture = new TestFixture().WithToken(token);

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        result.Error().Should().Be(new RefreshTokenInvalid());
    }

    [Fact]
    public async Task RefreshAsync_UserDisabledSinceTheTokenWasRead_ReturnsAccountDisabledAndStoresNothing()
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner()), Owner(isDisabled: true));

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new AccountDisabled());
            fixture.Added.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RefreshAsync_ValidToken_RotatesItIntoTheNewTokenAndReturnsTheSessionOfTheLockedUser()
    {
        var token = ActiveToken(Owner());
        var locked = Owner();
        var fixture = new TestFixture().WithToken(token, locked);

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        var expectedHash = Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(result.Value().RefreshToken)));
        var successor = fixture.Added.Should().ContainSingle().Which;
        Assert.Multiple(() =>
        {
            result.Value().AccessToken.Should().Be("access_token");
            result.Value().User.Should().BeSameAs(locked);
            successor.Id.Should().Be(NewTokenId);
            successor.UserId.Should().Be(OwnerId);
            successor.TokenHash.Should().Be(expectedHash);
            successor.CreatedAt.Should().Be(FixedNow);
            successor.ExpiresAt.Should().Be(FixedNow + Duration.FromDays(30));
            (token.RevokedAt, token.ReplacedById).Should().Be((FixedNow, NewTokenId));
        });
        await NoSessionEndedAsync(fixture);
    }

    [Fact]
    public async Task RefreshAsync_TheLockFails_PropagatesException()
    {
        var fixture = new TestFixture().WithToken(ActiveToken(Owner()));
        fixture.Users.ChangeAccountAsync(Arg.Any<Guid>(), Arg.Any<Func<User?, Action<Guid>, Task<ServiceResult<AuthTokens, IRefreshError>>>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ServiceResult<AuthTokens, IRefreshError>>(new InvalidOperationException("DB error")));

        var act = async () => await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ==========================================================================
    // RefreshAsync: a rotated token (ADR 0017)
    // ==========================================================================

    [Theory]
    [InlineData(29)]
    [InlineData(30)]
    public async Task RefreshAsync_TokenRotatedLastWithinTheWindow_RotatesItsSuccessorAndReturnsANewSession(int secondsLater)
    {
        var token = RotatedToken(Owner(), FixedNow);
        var fixture = new TestFixture(timeline).WithToken(token);
        timeline.Clock.Advance(TimeSpan.FromSeconds(secondsLater));

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        var later = FixedNow + Duration.FromSeconds(secondsLater);
        Assert.Multiple(() =>
        {
            result.IsSuccess.Should().BeTrue();
            fixture.Added.Should().ContainSingle().Which.CreatedAt.Should().Be(later);
            (token.ReplacedBy!.RevokedAt, token.ReplacedBy.ReplacedById).Should().Be((later, NewTokenId));
            (token.RevokedAt, token.ReplacedById).Should().Be((FixedNow, SuccessorId));
        });
        await NoSessionEndedAsync(fixture);
    }

    [Theory]
    [InlineData(31, Successor.Active)]
    [InlineData(2, Successor.RotatedOn)]
    public async Task RefreshAsync_TokenRotatedLastAfterTheWindowOrAnOlderOne_RevokesEverySessionAndReturnsTokenInvalid(int secondsLater, Successor successor)
    {
        var fixture = new TestFixture(timeline).WithToken(RotatedToken(Owner(), FixedNow, successor));
        timeline.Clock.Advance(TimeSpan.FromSeconds(secondsLater));

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        result.Error().Should().Be(new RefreshTokenInvalid());
        fixture.Added.Should().BeEmpty();
        await fixture.Tokens.Received(1).RevokeAllActiveByUserIdAsync(
            OwnerId, FixedNow + Duration.FromSeconds(secondsLater), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(31)]
    public async Task RefreshAsync_TokenWhoseSuccessorWasEndedNotRotatedOn_ReturnsTokenInvalidAndLeavesTheOtherSessions(int secondsLater)
    {
        var token = RotatedToken(Owner(), FixedNow, Successor.Ended);
        var fixture = new TestFixture(timeline).WithToken(token);
        timeline.Clock.Advance(TimeSpan.FromSeconds(secondsLater));

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new RefreshTokenInvalid());
            fixture.Added.Should().BeEmpty();
            token.ReplacedBy!.RevokedAt.Should().Be(FixedNow + Duration.FromSeconds(1));
        });
        await NoSessionEndedAsync(fixture);
    }

    [Fact]
    public async Task RefreshAsync_TokenRotatedLastForADisabledUser_ReturnsAccountDisabledWithoutRotating()
    {
        var token = RotatedToken(Owner(isDisabled: true), FixedNow);
        var fixture = new TestFixture(timeline).WithToken(token);
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        var result = await fixture.CreateTestee().RefreshAsync(ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            result.Error().Should().Be(new AccountDisabled());
            fixture.Added.Should().BeEmpty();
            token.ReplacedBy!.RevokedAt.Should().BeNull();
        });
    }

    // ==========================================================================
    // RevokeAsync
    // ==========================================================================

    private static readonly Guid CallerId = Guid.Parse("c0000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherUserId = Guid.Parse("c0000000-0000-0000-0000-000000000002");

    private static User Caller => TestUsers.New(id: CallerId);

    [Fact]
    public async Task RevokeAsync_TokenNotFound_ChangesNothing()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAsync_LooksUpTheSha256OfTheDecodedToken()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        await fixture.Tokens.Received(1).FindByHashAsync(ValidRawTokenHash, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAsync_TokenNotBase64_LeavesEveryTokenAlone()
    {
        var token = ActiveToken(Caller);
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, "!!!", CancellationToken.None);

        Assert.Multiple(() =>
        {
            token.RevokedAt.Should().BeNull();
            fixture.Tokens.ReceivedCalls().Should().BeEmpty();
        });
    }

    [Fact]
    public async Task RevokeAsync_ActiveToken_RevokesOnlyIt()
    {
        var token = ActiveToken(Caller);
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        token.RevokedAt.Should().Be(FixedNow);
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAsync_RevokedWithoutASuccessor_KeepsWhenItWasRevokedAndEndsNoOtherSession()
    {
        var token = ActiveToken(Caller);
        token.RevokedAt = FixedNow - Duration.FromHours(1);
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        token.RevokedAt.Should().Be(FixedNow - Duration.FromHours(1));
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public async Task RevokeAsync_RotatedWithinTheWindow_RevokesOnlyItsSuccessor(int secondsAgo)
    {
        var token = RotatedToken(Caller, FixedNow - Duration.FromSeconds(secondsAgo));
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            token.ReplacedBy!.RevokedAt.Should().Be(FixedNow);
            token.RevokedAt.Should().Be(FixedNow - Duration.FromSeconds(secondsAgo));
        });
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(31, Successor.Active)]
    [InlineData(1, Successor.RotatedOn)]
    public async Task RevokeAsync_RotatedOutsideTheWindowOrAnOlderToken_EndsEverySessionOfTheCaller(int secondsAgo, Successor successor)
    {
        var token = RotatedToken(Caller, FixedNow - Duration.FromSeconds(secondsAgo), successor);
        var successorRevokedAt = token.ReplacedBy!.RevokedAt;
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        await fixture.Tokens.Received(1).RevokeAllActiveByUserIdAsync(CallerId, FixedNow, Arg.Any<CancellationToken>());
        token.ReplacedBy.RevokedAt.Should().Be(successorRevokedAt);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(31)]
    public async Task RevokeAsync_RotatedIntoASuccessorThatWasEnded_ChangesNothing(int secondsAgo)
    {
        var token = RotatedToken(Caller, FixedNow - Duration.FromSeconds(secondsAgo), Successor.Ended);
        var successorRevokedAt = token.ReplacedBy!.RevokedAt;
        var fixture = new TestFixture().WithToken(token);

        await fixture.CreateTestee().RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        token.ReplacedBy.RevokedAt.Should().Be(successorRevokedAt);
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAsync_AnotherUsersActiveToken_ChangesNothing()
    {
        var token = ActiveToken(TestUsers.New(id: OtherUserId));
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        token.RevokedAt.Should().BeNull();
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(31)]
    public async Task RevokeAsync_AnotherUsersRotatedToken_ChangesNothing(int rotatedSecondsAgo)
    {
        var token = RotatedToken(TestUsers.New(id: OtherUserId), FixedNow - Duration.FromSeconds(rotatedSecondsAgo));
        var fixture = new TestFixture().WithToken(token);
        var testee = fixture.CreateTestee();

        await testee.RevokeAsync(CallerId, ValidRawToken, CancellationToken.None);

        Assert.Multiple(() =>
        {
            token.RevokedAt.Should().Be(FixedNow - Duration.FromSeconds(rotatedSecondsAgo));
            token.ReplacedBy!.RevokedAt.Should().BeNull();
        });
        await fixture.Tokens.DidNotReceive().RevokeAllActiveByUserIdAsync(Arg.Any<Guid>(), Arg.Any<Instant>(), Arg.Any<CancellationToken>());
    }
}
