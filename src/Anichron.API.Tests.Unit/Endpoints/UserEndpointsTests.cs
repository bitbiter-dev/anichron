using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class UserEndpointsTests
{
    private static readonly ChangePasswordRequest ValidRequest = new("OldPass123!", "NewPass456!");

    private static ClaimsPrincipal PrincipalWithGuid(Guid userId)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())]));

    private static ClaimsPrincipal PrincipalWithClaim(string value)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, value)]));

    private static ClaimsPrincipal PrincipalWithoutNameIdentifier()
        => new(new ClaimsIdentity([]));

    // ==========================================================================
    // GetMeAsync — claims parsing
    // ==========================================================================

    [Fact]
    public async Task GetMeAsync_MissingNameIdentifierClaim_ReturnsUnauthorized()
    {
        var repository = Substitute.For<IUserRepository>();

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithoutNameIdentifier(), repository, new UserProfiles(Substitute.For<IUserStorageConfigRepository>()), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await repository.DidNotReceive().FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMeAsync_NonGuidNameIdentifierClaim_ReturnsUnauthorized()
    {
        var repository = Substitute.For<IUserRepository>();

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithClaim("not-a-guid"), repository, new UserProfiles(Substitute.For<IUserStorageConfigRepository>()), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await repository.DidNotReceive().FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // GetMeAsync — happy path
    // ==========================================================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetMeAsync_UserFound_ReturnsOkWithProfileSayingWhetherTheUserHasAStorageConfig(bool hasStorageConfig)
    {
        var userId = Guid.NewGuid();
        var dbUser = new User
        {
            Id = userId,
            Username = "alice",
            Email = "alice@example.com",
            IsAdmin = false,
            MustChangePassword = false
        };
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(dbUser);
        var storageConfigs = Substitute.For<IUserStorageConfigRepository>();
        storageConfigs.AnyActiveByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(hasStorageConfig);

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithGuid(userId), repository, new UserProfiles(storageConfigs), CancellationToken.None);

        var ok = result.Should()
            .BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserProfileResponse>>().Subject;
        ok.Value.Should().Be(new UserProfileResponse(userId, "alice", "alice@example.com", false, false, hasStorageConfig));
    }

    // ==========================================================================
    // GetMeAsync — not found
    // ==========================================================================

    [Fact]
    public async Task GetMeAsync_UserNotFound_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithGuid(userId), repository, new UserProfiles(Substitute.For<IUserStorageConfigRepository>()), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
    }

    // ==========================================================================
    // ChangePasswordAsync — claims parsing
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_MissingNameIdentifierClaim_ReturnsUnauthorized()
    {
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();

        var result = await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithoutNameIdentifier(), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await authService.DidNotReceive().ChangePasswordAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_NonGuidNameIdentifierClaim_ReturnsUnauthorized()
    {
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();

        var result = await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithClaim("not-a-guid"), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await authService.DidNotReceive().ChangePasswordAsync(
            Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // Happy path
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_ValidClaim_CallsAuthServiceWithCorrectUserId()
    {
        var userId = Guid.NewGuid();
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();
        authService.ChangePasswordAsync(userId, ValidRequest.CurrentPassword, ValidRequest.NewPassword, Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access", "refresh", TimeSpan.FromMinutes(15), new User()));
        mapper.GetChangePasswordResultAsync(Arg.Any<ServiceResult<AuthTokens, IChangePasswordError>>(), Arg.Any<HttpContext>())
            .Returns(Results.NoContent());

        await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithGuid(userId), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        await authService.Received(1).ChangePasswordAsync(
            userId, ValidRequest.CurrentPassword, ValidRequest.NewPassword, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidClaim_ReturnsMappedResult()
    {
        var userId = Guid.NewGuid();
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();
        var expectedResult = Results.NoContent();
        authService.ChangePasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access", "refresh", TimeSpan.FromMinutes(15), new User()));
        mapper.GetChangePasswordResultAsync(Arg.Any<ServiceResult<AuthTokens, IChangePasswordError>>(), Arg.Any<HttpContext>())
            .Returns(expectedResult);

        var result = await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithGuid(userId), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        result.Should().BeSameAs(expectedResult);
    }

    // ==========================================================================
    // GetPreferencesAsync
    // ==========================================================================

    [Fact]
    public async Task GetPreferencesAsync_MissingNameIdentifier_ReturnsUnauthorized()
    {
        var repository = Substitute.For<IUserRepository>();

        var result = await UserEndpoints.GetPreferencesAsync(
            PrincipalWithoutNameIdentifier(), repository, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await repository.DidNotReceive().FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPreferencesAsync_UserNotFound_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await UserEndpoints.GetPreferencesAsync(
            PrincipalWithGuid(userId), repository, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetPreferencesAsync_UserFound_ReturnsPreferences(bool enabled)
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, StoryYearTransitionEnabled = enabled };
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(user);

        var result = await UserEndpoints.GetPreferencesAsync(
            PrincipalWithGuid(userId), repository, CancellationToken.None);

        var ok = result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserPreferencesResponse>>().Subject;
        ok.Value.Should().Be(new UserPreferencesResponse(enabled));
    }

    // ==========================================================================
    // PatchPreferencesAsync
    // ==========================================================================

    [Fact]
    public async Task PatchPreferencesAsync_MissingNameIdentifier_ReturnsUnauthorized()
    {
        var repository = Substitute.For<IUserRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();

        var result = await UserEndpoints.PatchPreferencesAsync(
            new PatchUserPreferencesRequest(), PrincipalWithoutNameIdentifier(), repository, unitOfWork, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchPreferencesAsync_UserNotFound_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var repository = Substitute.For<IUserRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await UserEndpoints.PatchPreferencesAsync(
            new PatchUserPreferencesRequest(false), PrincipalWithGuid(userId), repository, unitOfWork, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchPreferencesAsync_DisablesTransition_PersistsAndReturnsUpdated()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, StoryYearTransitionEnabled = true };
        var repository = Substitute.For<IUserRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(user);

        var result = await UserEndpoints.PatchPreferencesAsync(
            new PatchUserPreferencesRequest(false), PrincipalWithGuid(userId), repository, unitOfWork, CancellationToken.None);

        user.StoryYearTransitionEnabled.Should().BeFalse();
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        var ok = result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserPreferencesResponse>>().Subject;
        ok.Value.Should().Be(new UserPreferencesResponse(false));
    }

    [Fact]
    public async Task PatchPreferencesAsync_NullField_DoesNotChangeExistingValue()
    {
        var userId = Guid.NewGuid();
        var user = new User { Id = userId, StoryYearTransitionEnabled = true };
        var repository = Substitute.For<IUserRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(user);

        var result = await UserEndpoints.PatchPreferencesAsync(
            new PatchUserPreferencesRequest(), PrincipalWithGuid(userId), repository, unitOfWork, CancellationToken.None);

        user.StoryYearTransitionEnabled.Should().BeTrue();
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        var ok = result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserPreferencesResponse>>().Subject;
        ok.Value.Should().Be(new UserPreferencesResponse(true));
    }

    // ==========================================================================
    // Auth service error
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_ValidClaim_AuthServiceReturnsError_ReturnsMappedResult()
    {
        var userId = Guid.NewGuid();
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();
        ServiceResult<AuthTokens, IChangePasswordError> failureResult = new CurrentPasswordWrong();
        var expectedResult = Results.Problem(statusCode: 400);
        authService.ChangePasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(failureResult);
        mapper.GetChangePasswordResultAsync(failureResult, Arg.Any<HttpContext>())
            .Returns(expectedResult);

        var result = await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithGuid(userId), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        result.Should().BeSameAs(expectedResult);
        await mapper.Received(1).GetChangePasswordResultAsync(failureResult, Arg.Any<HttpContext>());
    }
}
