using Anichron.API.Endpoints;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class SessionResponseMapperTests
{
    private static readonly Instant FixedNow = Instant.FromUtc(2026, 1, 1, 12, 0, 0);

    private const string ExpiredRefreshCookie =
        $"{AuthEndpoints.RefreshTokenCookieName}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; secure; samesite=strict; httponly";

    private const string ExpiredMediaCookie =
        "__Secure-media_token=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/api/v1/proxies; secure; samesite=strict; httponly";

    private sealed class TestFixture
    {
        private readonly IClock _clock = Substitute.For<IClock>();
        private readonly AuthCookieSettings _cookieSettings;
        private readonly PasswordPolicy _passwordPolicy;

        public TestFixture(PasswordPolicy? passwordPolicy = null)
        {
            _passwordPolicy = passwordPolicy ?? new PasswordPolicy();
            _clock.GetCurrentInstant().Returns(FixedNow);
            _cookieSettings = new() { AccessTokenMinutes = 15, RefreshTokenDays = 7 };
        }

        public IUserStorageConfigRepository StorageConfigs { get; } = Substitute.For<IUserStorageConfigRepository>();

        public SessionResponseMapper CreateTestee()
            => new(_cookieSettings, _clock, new UserProfiles(StorageConfigs), Options.Create(new UsernamePolicy()), Options.Create(_passwordPolicy));
    }

    private static DefaultHttpContext NewHttp(bool withRefreshCookie = false)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<JsonOptions>(_ => { });
        var http = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
        };
        if (withRefreshCookie)
            http.Request.Headers.Cookie = $"{AuthEndpoints.RefreshTokenCookieName}=old_token";
        http.Response.Body = new MemoryStream();
        return http;
    }

    private static string[] SetCookiesNamed(HttpContext http, string name)
        => [.. http.Response.Headers.SetCookie.Select(header => header!).Where(header => header.StartsWith($"{name}=", StringComparison.Ordinal))];

    private static Task<string> ReadBodyAsync(HttpResponse response)
    {
        response.Body.Seek(0, SeekOrigin.Begin);
        return new StreamReader(response.Body).ReadToEndAsync();
    }

    // ==========================================================================
    // GetRegistrationResult
    // ==========================================================================

    [Fact]
    public async Task GetRegistrationResult_Success_Returns200SetsRefreshCookieAndOmitsTokenFromBody()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetRegistrationResultAsync(
            new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), new User { SecurityStamp = Guid.Empty }),
            http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(200);
            SetCookiesNamed(http, AuthEndpoints.RefreshTokenCookieName).Should().Equal(
                "__Host-refresh_token=ref_token; expires=Thu, 08 Jan 2026 12:00:00 GMT; path=/; secure; samesite=strict; httponly");
            body.Should().Contain("acc_token");
            body.Should().NotContain("ref_token");
        });
    }

    // ==========================================================================
    // GetLoginResult
    // ==========================================================================

    [Fact]
    public async Task GetLoginResult_SuccessWithCookie_Returns200SetsRefreshCookieAndOmitsTokenFromBody()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetLoginResultAsync(
            new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), new User { SecurityStamp = Guid.Empty }), http, setCookie: true);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);
        var setCookie = http.Response.Headers.SetCookie.ToString();

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(200);
            setCookie.Should().Contain($"{AuthEndpoints.RefreshTokenCookieName}=ref_token");
            body.Should().Contain("acc_token");
            body.Should().NotContain("ref_token");
        });
    }

    [Fact]
    public async Task GetLoginResult_SuccessWithoutCookie_Returns200AndIncludesTokenInBody()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetLoginResultAsync(
            new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), new User { SecurityStamp = Guid.Empty }), http, setCookie: false);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(200);
            http.Response.Headers.SetCookie.ToString().Should().NotContain("refresh_token");
            body.Should().Contain("acc_token");
            body.Should().Contain("ref_token");
        });
    }

    // ==========================================================================
    // GetRefreshResult
    // ==========================================================================

    [Fact]
    public async Task GetRefreshResult_SuccessWithCookie_Returns200AndSetsRefreshCookie()
    {
        var http = NewHttp(withRefreshCookie: true);
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetRefreshResultAsync(
            new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), new User { SecurityStamp = Guid.Empty }), http);
        await result.ExecuteAsync(http);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(200);
            http.Response.Headers.SetCookie.ToString().Should().Contain($"{AuthEndpoints.RefreshTokenCookieName}=ref_token");
        });
    }

    [Fact]
    public async Task GetRefreshResult_SuccessWithoutCookie_Returns200AndIncludesTokenInBody()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetRefreshResultAsync(
            new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), new User { SecurityStamp = Guid.Empty }), http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(200);
            body.Should().Contain("ref_token");
        });
    }

    private static IRefreshError RefreshRefusal(string code)
        => code switch
        {
            "account_disabled" => new AccountDisabled(),
            "refresh_token_invalid" => new RefreshTokenInvalid(),
            _ => throw new ArgumentOutOfRangeException(nameof(code)),
        };

    [Theory]
    [InlineData("refresh_token_invalid")]
    [InlineData("account_disabled")]
    public async Task GetRefreshResult_RefusedWithTheCookie_Returns401AndClearsTheSession(string code)
    {
        var http = NewHttp(withRefreshCookie: true);
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetRefreshResultAsync(ServiceResult.Fail<AuthTokens, IRefreshError>(RefreshRefusal(code)), http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(401);
            body.Should().Contain($"\"code\":\"{code}\"");
            http.Response.Headers["Clear-Site-Data"].ToString().Should().Be("\"cache\"");
            SetCookiesNamed(http, AuthEndpoints.RefreshTokenCookieName).Should().Equal(
                ExpiredRefreshCookie);
            SetCookiesNamed(http, "__Secure-media_token").Should().Equal(
                ExpiredMediaCookie);
        });
    }

    [Theory]
    [InlineData("refresh_token_invalid")]
    [InlineData("account_disabled")]
    public async Task GetRefreshResult_RefusedWithoutTheCookie_Returns401AndClearsNothing(string code)
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        var result = await testee.GetRefreshResultAsync(ServiceResult.Fail<AuthTokens, IRefreshError>(RefreshRefusal(code)), http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(401);
            body.Should().Contain($"\"code\":\"{code}\"");
            http.Response.Headers.Should().NotContainKey("Clear-Site-Data");
            http.Response.Headers.SetCookie.Should().BeEmpty();
        });
    }

    // ==========================================================================
    // The media cookie (ADR 0013)
    // ==========================================================================

    private static async Task<HttpContext> SignInAsync(SessionResponseMapper testee, string kind, bool setCookie, User? user = null)
    {
        var tokens = new AuthTokens("acc_token", "ref_token", TimeSpan.FromMinutes(15), user ?? new User { SecurityStamp = Guid.Empty });
        var http = NewHttp(withRefreshCookie: setCookie);
        var result = kind switch
        {
            "register" => await testee.GetRegistrationResultAsync(tokens, http),
            "login" => await testee.GetLoginResultAsync(tokens, http, setCookie),
            "change-password" => await testee.GetChangePasswordResultAsync(tokens, http),
            _ => await testee.GetRefreshResultAsync(tokens, http),
        };
        await result.ExecuteAsync(http);
        return http;
    }

    [Theory]
    [InlineData("register")]
    [InlineData("login")]
    [InlineData("refresh")]
    [InlineData("change-password")]
    public async Task CookieSignIn_SetsTheMediaCookieForTheProxyRouteUntilTheAccessTokenExpires(string kind)
    {
        var testee = new TestFixture().CreateTestee();

        var http = await SignInAsync(testee, kind, setCookie: true);

        SetCookiesNamed(http, "__Secure-media_token").Should().Equal(
            "__Secure-media_token=acc_token; expires=Thu, 01 Jan 2026 12:15:00 GMT; path=/api/v1/proxies; secure; samesite=strict; httponly");
    }

    [Theory]
    [InlineData("login")]
    [InlineData("refresh")]
    [InlineData("change-password")]
    public async Task BodySignIn_SetsNoMediaCookie(string kind)
    {
        var testee = new TestFixture().CreateTestee();

        var http = await SignInAsync(testee, kind, setCookie: false);

        http.Response.Headers.SetCookie.Should().BeEmpty();
    }

    // ==========================================================================
    // The user profile
    // ==========================================================================

    public static TheoryData<string, bool> SignInsWithAndWithoutAStorageConfig => new()
    {
        { "register", true },
        { "register", false },
        { "login", true },
        { "login", false },
        { "refresh", true },
        { "refresh", false },
        { "change-password", true },
        { "change-password", false },
    };

    [Theory]
    [MemberData(nameof(SignInsWithAndWithoutAStorageConfig))]
    public async Task SignIn_SaysInTheUserProfileWhetherTheUserHasAStorageConfig(string kind, bool hasStorageConfig)
    {
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.Parse("33333333-3333-3333-3333-333333333333") };
        var fixture = new TestFixture();
        fixture.StorageConfigs.AnyEnabledByUserIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(hasStorageConfig);

        var http = await SignInAsync(fixture.CreateTestee(), kind, setCookie: true, user);
        var body = await ReadBodyAsync(http.Response);

        body.Should().Contain($"\"hasStorageConfig\":{(hasStorageConfig ? "true" : "false")}");
        await fixture.StorageConfigs.Received(1).AnyEnabledByUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("login", "de-CH", "\"language\":\"de-CH\"")]
    [InlineData("refresh", "de", "\"language\":\"de\"")]
    [InlineData("refresh", null, "\"language\":null")]
    public async Task SignIn_CarriesTheUsersLanguageInTheProfile(string kind, string? language, string expected)
    {
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.Parse("33333333-3333-3333-3333-333333333333"), Language = language };

        var http = await SignInAsync(new TestFixture().CreateTestee(), kind, setCookie: true, user);

        (await ReadBodyAsync(http.Response)).Should().Contain(expected);
    }

    [Fact]
    public async Task RefusedSignIn_AsksNothingAboutStorageConfigs()
    {
        var fixture = new TestFixture();

        await fixture.CreateTestee().GetLoginResultAsync(new InvalidCredentials(), NewHttp(), setCookie: true);

        await fixture.StorageConfigs.DidNotReceive().AnyEnabledByUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // ClearSession
    // ==========================================================================

    [Fact]
    public void ClearSession_DeletesTheRefreshCookieWithTheAttributesItWasSetWith()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        testee.ClearSession(http);

        SetCookiesNamed(http, AuthEndpoints.RefreshTokenCookieName).Should().Equal(
            ExpiredRefreshCookie);
    }

    [Fact]
    public void ClearSession_AsksTheBrowserToDropItsCachedResponses()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        testee.ClearSession(http);

        http.Response.Headers["Clear-Site-Data"].ToString().Should().Be("\"cache\"");
    }

    [Fact]
    public void ClearSession_DeletesTheMediaCookieWithTheAttributesItWasSetWith()
    {
        var http = NewHttp();
        var testee = new TestFixture().CreateTestee();

        testee.ClearSession(http);

        SetCookiesNamed(http, "__Secure-media_token").Should().Equal(
            ExpiredMediaCookie);
    }

    // ==========================================================================
    // GetChangePasswordResult
    // ==========================================================================

    [Fact]
    public async Task GetChangePasswordResult_PasswordTooShort_Returns422WithPolicyTooShortMessage()
    {
        var http = NewHttp();
        var policy = new PasswordPolicy { MinLength = 16 };
        var testee = new TestFixture(passwordPolicy: policy).CreateTestee();

        var result = await testee.GetChangePasswordResultAsync(new PasswordTooShort(), http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(422);
            body.Should().Contain(policy.TooShortMessage);
        });
    }

    [Fact]
    public async Task GetChangePasswordResult_PasswordTooLong_Returns422WithPolicyTooLongMessage()
    {
        var http = NewHttp();
        var policy = new PasswordPolicy { MaxLength = 64 };
        var testee = new TestFixture(passwordPolicy: policy).CreateTestee();

        var result = await testee.GetChangePasswordResultAsync(new PasswordTooLong(), http);
        await result.ExecuteAsync(http);
        var body = await ReadBodyAsync(http.Response);

        Assert.Multiple(() =>
        {
            http.Response.StatusCode.Should().Be(422);
            body.Should().Contain(policy.TooLongMessage);
        });
    }
}
