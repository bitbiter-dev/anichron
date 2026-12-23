using Anichron.API.Endpoints;
using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class UserEndpointsTests
{
    private static readonly ChangePasswordRequest ValidRequest = new("OldPass123!", "NewPass456!");

    private static ClaimsPrincipal PrincipalWithGuid(Guid userId)
        => SignedIn.As(userId);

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
            MustChangePassword = false,
            Language = "de-CH",
            StoryOpeningEnabled = false,
            StoryReactionsEnabled = true,
            StoryYearChangeEnabled = false,
            Glass = new Glass(12, 0.45m),
        };
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(dbUser);
        var storageConfigs = Substitute.For<IUserStorageConfigRepository>();
        storageConfigs.AnyEnabledByUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(hasStorageConfig);

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithGuid(userId), repository, new UserProfiles(storageConfigs), CancellationToken.None);

        var ok = result.Should()
            .BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserProfileResponse>>().Subject;
        ok.Value.Should().Be(new UserProfileResponse(userId, "alice", "alice@example.com", false, false, hasStorageConfig, "de-CH", false, true, false,
            new GlassValue(12, 0.45m)));
    }

    [Fact]
    public async Task GetMeAsync_GlassUnset_CarriesNoGlass()
    {
        var userId = Guid.NewGuid();
        var repository = Substitute.For<IUserRepository>();
        repository.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });

        var result = await UserEndpoints.GetMeAsync(
            PrincipalWithGuid(userId), repository, new UserProfiles(Substitute.For<IUserStorageConfigRepository>()), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.Ok<UserProfileResponse>>()
            .Which.Value!.Glass.Should().BeNull();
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
            Arg.Any<AccessToken>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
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
            Arg.Any<AccessToken>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // Happy path
    // ==========================================================================

    [Fact]
    public async Task ChangePasswordAsync_ValidClaims_CallsAuthServiceWithTheAccessToken()
    {
        var userId = Guid.NewGuid();
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();
        authService.ChangePasswordAsync(SignedIn.Token(userId), ValidRequest.CurrentPassword, ValidRequest.NewPassword, Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access", "refresh", TimeSpan.FromMinutes(15), new User()));
        mapper.GetChangePasswordResultAsync(Arg.Any<ServiceResult<AuthTokens, IChangePasswordError>>(), Arg.Any<HttpContext>())
            .Returns(Results.NoContent());

        await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithGuid(userId), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        await authService.Received(1).ChangePasswordAsync(
            SignedIn.Token(userId), ValidRequest.CurrentPassword, ValidRequest.NewPassword, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidClaim_ReturnsMappedResult()
    {
        var userId = Guid.NewGuid();
        var authService = Substitute.For<IAuthService>();
        var mapper = Substitute.For<ISessionResponseMapper>();
        var expectedResult = Results.NoContent();
        authService.ChangePasswordAsync(Arg.Any<AccessToken>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new AuthTokens("access", "refresh", TimeSpan.FromMinutes(15), new User()));
        mapper.GetChangePasswordResultAsync(Arg.Any<ServiceResult<AuthTokens, IChangePasswordError>>(), Arg.Any<HttpContext>())
            .Returns(expectedResult);

        var result = await UserEndpoints.ChangePasswordAsync(
            ValidRequest, PrincipalWithGuid(userId), new DefaultHttpContext(), authService, mapper,
            CancellationToken.None);

        result.Should().BeSameAs(expectedResult);
    }

    // ==========================================================================
    // SetLanguageAsync
    // ==========================================================================

    [Fact]
    public async Task SetLanguageAsync_MissingNameIdentifier_ReturnsUnauthorized()
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetLanguageAsync(
            new SetLanguageRequest("de"), PrincipalWithoutNameIdentifier(), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await profiles.DidNotReceive().SetLanguageAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("de")]
    [InlineData("gsw")]
    [InlineData("de-CH")]
    [InlineData("DE-ch")]
    [InlineData("de-1996")]
    [InlineData("zh-Hant-TW")]
    [InlineData("abc-abcdefgh-abcdefgh-abcdefgh")]
    [InlineData(null)]
    public async Task SetLanguageAsync_WellFormedTagOrNull_SavesItAsSent(string? language)
    {
        var userId = Guid.NewGuid();
        var profiles = Substitute.For<IProfileService>();
        profiles.SetLanguageAsync(userId, language, Arg.Any<CancellationToken>()).Returns(true);

        var result = await UserEndpoints.SetLanguageAsync(
            new SetLanguageRequest(language), PrincipalWithGuid(userId), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NoContent>();
        await profiles.Received(1).SetLanguageAsync(userId, language, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("e")]
    [InlineData("engl")]
    [InlineData("1n")]
    [InlineData("e1")]
    [InlineData("en-a")]
    [InlineData("en-abcdefghi")]
    [InlineData("en-aa-bb-cc-dd")]
    [InlineData("en_US")]
    [InlineData("en-")]
    [InlineData("en-U$")]
    [InlineData(" en")]
    [InlineData("en ")]
    [InlineData("en\n")]
    [InlineData("en-US-x")]
    public async Task SetLanguageAsync_MalformedTag_IsAValidationProblemAndSavesNothing(string language)
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetLanguageAsync(
            new SetLanguageRequest(language), PrincipalWithGuid(Guid.NewGuid()), profiles, CancellationToken.None);

        ProblemAssertions.AssertInvalidField(result, "language", "invalid_language", "language must be a language tag, such as de-CH, or null.");
        await profiles.DidNotReceive().SetLanguageAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetLanguageAsync_UserGone_ReturnsNotFound()
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetLanguageAsync(
            new SetLanguageRequest("de"), PrincipalWithGuid(Guid.NewGuid()), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
    }

    // ==========================================================================
    // SetEnabledHandlerFor: the animation switches
    // ==========================================================================

    private static SetEnabled Recording(List<(IProfileService Profiles, Guid UserId, bool Enabled, CancellationToken Ct)> calls, bool found)
        => (profiles, userId, enabled, ct) =>
        {
            calls.Add((profiles, userId, enabled, ct));
            return Task.FromResult(found);
        };

    [Fact]
    public async Task SetEnabled_MissingNameIdentifier_ReturnsUnauthorizedAndSetsNothing()
    {
        List<(IProfileService, Guid, bool, CancellationToken)> calls = [];

        var result = await UserEndpoints.SetEnabledHandlerFor(Recording(calls, found: true))(
            new SetEnabledRequest(false), PrincipalWithoutNameIdentifier(), Substitute.For<IProfileService>(), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetEnabled_UserFound_SetsItAsSentAndReturnsNoContent(bool enabled)
    {
        var userId = Guid.NewGuid();
        var profiles = Substitute.For<IProfileService>();
        using var cts = new CancellationTokenSource();
        List<(IProfileService, Guid, bool, CancellationToken)> calls = [];

        var result = await UserEndpoints.SetEnabledHandlerFor(Recording(calls, found: true))(
            new SetEnabledRequest(enabled), PrincipalWithGuid(userId), profiles, cts.Token);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NoContent>();
        calls.Should().Equal((profiles, userId, enabled, cts.Token));
    }

    [Fact]
    public async Task SetEnabled_UserGone_ReturnsNotFound()
    {
        var result = await UserEndpoints.SetEnabledHandlerFor(Recording([], found: false))(
            new SetEnabledRequest(true), PrincipalWithGuid(Guid.NewGuid()), Substitute.For<IProfileService>(), CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
    }

    [Fact]
    public void SetEnabledRequest_WithoutEnabled_IsRefused()
    {
        var read = () => JsonSerializer.Deserialize<SetEnabledRequest>("{}", JsonSerializerOptions.Web);

        read.Should().Throw<JsonException>().WithMessage("*enabled*");
    }

    [Theory]
    [InlineData("opening", true)]
    [InlineData("opening", false)]
    [InlineData("reactions", true)]
    [InlineData("reactions", false)]
    [InlineData("year-change", true)]
    [InlineData("year-change", false)]
    public async Task PutASwitch_SetsThatSwitchAloneAsSent(string path, bool enabled)
    {
        var userId = Guid.NewGuid();
        var profiles = Substitute.For<IProfileService>();
        profiles.SetOpeningAsync(userId, enabled, Arg.Any<CancellationToken>()).Returns(true);
        profiles.SetReactionsAsync(userId, enabled, Arg.Any<CancellationToken>()).Returns(true);
        profiles.SetYearChangeAsync(userId, enabled, Arg.Any<CancellationToken>()).Returns(true);
        await using var app = await AuthenticatedTestApp.StartAsync(api => api.MapUserEndpoints(), services => services.AddSingleton(profiles));
        using var request = AuthenticatedTestApp.Get($"/api/v1/users/me/{path}", userId);
        request.Method = HttpMethod.Put;
        request.Content = JsonContent.Create(new { enabled });

        using var response = await app.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await profiles.Received(path == "opening" ? 1 : 0).SetOpeningAsync(userId, enabled, Arg.Any<CancellationToken>());
        await profiles.Received(path == "reactions" ? 1 : 0).SetReactionsAsync(userId, enabled, Arg.Any<CancellationToken>());
        await profiles.Received(path == "year-change" ? 1 : 0).SetYearChangeAsync(userId, enabled, Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // SetGlassAsync
    // ==========================================================================

    private static SetGlassRequest GlassRequest(string json)
        => JsonSerializer.Deserialize<SetGlassRequest>(json, JsonSerializerOptions.Web)!;

    [Fact]
    public async Task SetGlassAsync_MissingNameIdentifier_ReturnsUnauthorized()
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetGlassAsync(
            GlassRequest(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":0.3}}"""), PrincipalWithoutNameIdentifier(), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
        await profiles.DidNotReceive().SetGlassAsync(Arg.Any<Guid>(), Arg.Any<Glass?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":0.3}}""", 10, "0.3")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":0,"opacity":0.2}}""", 0, "0.2")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":24,"opacity":0.95}}""", 24, "0.95")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":7,"opacity":0.35}}""", 7, "0.35")]
    public async Task SetGlassAsync_InRangeOnItsStep_SavesItAsSent(string json, int blur, string opacity)
    {
        var userId = Guid.NewGuid();
        var expected = new Glass(blur, decimal.Parse(opacity, CultureInfo.InvariantCulture));
        var profiles = Substitute.For<IProfileService>();
        profiles.SetGlassAsync(userId, expected, Arg.Any<CancellationToken>()).Returns(true);

        var result = await UserEndpoints.SetGlassAsync(GlassRequest(json), PrincipalWithGuid(userId), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NoContent>();
        await profiles.Received(1).SetGlassAsync(userId, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetGlassAsync_Null_ResetsToTheDefault()
    {
        var userId = Guid.NewGuid();
        var profiles = Substitute.For<IProfileService>();
        profiles.SetGlassAsync(userId, null, Arg.Any<CancellationToken>()).Returns(true);

        var result = await UserEndpoints.SetGlassAsync(
            GlassRequest(/*lang=json,strict*/ """{"glass":null}"""), PrincipalWithGuid(userId), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NoContent>();
        await profiles.Received(1).SetGlassAsync(userId, null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":0.33}}""")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":-1,"opacity":0.3}}""")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":25,"opacity":0.3}}""")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":0.15}}""")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":1}}""")]
    public async Task SetGlassAsync_OutOfRangeOrOffItsStep_IsAValidationProblemAndSavesNothing(string json)
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetGlassAsync(GlassRequest(json), PrincipalWithGuid(Guid.NewGuid()), profiles, CancellationToken.None);

        ProblemAssertions.AssertInvalidField(result, "glass", "invalid_glass",
            "glass must be null, or a blur and an opacity within their limits and on their steps.");
        await profiles.DidNotReceive().SetGlassAsync(Arg.Any<Guid>(), Arg.Any<Glass?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetGlassAsync_UserGone_ReturnsNotFound()
    {
        var profiles = Substitute.For<IProfileService>();

        var result = await UserEndpoints.SetGlassAsync(
            GlassRequest(/*lang=json,strict*/ """{"glass":{"blur":10,"opacity":0.3}}"""), PrincipalWithGuid(Guid.NewGuid()), profiles, CancellationToken.None);

        result.Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.NotFound>();
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"glass":{"opacity":0.3}}""", "blur")]
    [InlineData(/*lang=json,strict*/ """{"glass":{"blur":10}}""", "opacity")]
    public void SetGlassRequest_WithoutAPart_IsRefused(string json, string missing)
    {
        var read = () => GlassRequest(json);

        read.Should().Throw<JsonException>().WithMessage($"*{missing}*");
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
        authService.ChangePasswordAsync(Arg.Any<AccessToken>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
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
