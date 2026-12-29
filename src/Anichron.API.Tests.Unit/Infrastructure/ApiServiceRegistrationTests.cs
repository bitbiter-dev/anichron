using Anichron.API.Endpoints.Admin;
using Anichron.API.Infrastructure;
using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Anichron.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using System.Text;
using System.Text.Json.Serialization;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ApiServiceRegistrationTests
{
    private const string Secret = "0123456789abcdef0123456789abcdef-registration";

    private static IConfiguration Configuration(Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = Secret,
            ["Jwt:Issuer"] = "the-issuer",
            ["Jwt:Audience"] = "the-audience",
        };
        foreach (var (key, value) in extra ?? [])
            values[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static ServiceCollection AuthServices(IConfiguration? configuration = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthServices(configuration ?? Configuration());
        return services;
    }

    private static ServiceCollection EveryArea()
    {
        var services = AuthServices();
        services.AddMediaServices().AddStorageConfigServices();
        return services;
    }

    [Fact]
    public void AddApiSurface_SetsTheApiJsonOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiSurface(Configuration());
        using var provider = services.BuildServiceProvider();

        var json = provider.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;

        json.NumberHandling.Should().Be(JsonNumberHandling.Strict);
        json.RespectNullableAnnotations.Should().BeTrue();
        json.RespectRequiredConstructorParameters.Should().BeTrue();
    }

    // ==========================================================================
    // Service registrations
    // ==========================================================================

    public static TheoryData<Type, Type, ServiceLifetime> TypedRegistrations => new()
    {
        { typeof(IGuidFactory), typeof(TimeOrderedGuidFactory), ServiceLifetime.Singleton },
        { typeof(IJwtFactory), typeof(JwtFactory), ServiceLifetime.Singleton },
        { typeof(IPasswordHasher), typeof(Argon2PasswordHasher), ServiceLifetime.Singleton },
        { typeof(IUserRepository), typeof(EfUserRepository), ServiceLifetime.Scoped },
        { typeof(IRefreshTokenRepository), typeof(EfRefreshTokenRepository), ServiceLifetime.Scoped },
        { typeof(IInviteRepository), typeof(EfInviteRepository), ServiceLifetime.Scoped },
        { typeof(IUserStorageConfigRepository), typeof(EfUserStorageConfigRepository), ServiceLifetime.Scoped },
        { typeof(IMediaAssetReadRepository), typeof(EfMediaAssetReadRepository), ServiceLifetime.Scoped },
        { typeof(IAssetViewReader), typeof(EfAssetViewReader), ServiceLifetime.Scoped },
        { typeof(ISoftDeletedAssetReader), typeof(EfSoftDeletedAssetReader), ServiceLifetime.Scoped },
        { typeof(IFlashbackReader), typeof(EfFlashbackReader), ServiceLifetime.Scoped },
        { typeof(IAssetInteractionWriter), typeof(EfAssetInteractionWriter), ServiceLifetime.Scoped },
        { typeof(ISeenDayWriter), typeof(EfSeenDayWriter), ServiceLifetime.Scoped },
        { typeof(ILibraryReader), typeof(EfLibraryReader), ServiceLifetime.Scoped },
        { typeof(ILibraryVisitWriter), typeof(EfLibraryVisitWriter), ServiceLifetime.Scoped },
        { typeof(IProxyStore), typeof(ProxyStore), ServiceLifetime.Singleton },
        { typeof(IOriginalStore), typeof(OriginalStore), ServiceLifetime.Singleton },
        { typeof(IRegistrationValidator), typeof(RegistrationValidator), ServiceLifetime.Scoped },
        { typeof(ISignInFailures), typeof(EfSignInFailures), ServiceLifetime.Scoped },
        { typeof(ITokenService), typeof(TokenService), ServiceLifetime.Scoped },
        { typeof(IAuthService), typeof(AuthService), ServiceLifetime.Scoped },
        { typeof(IPasswordResetService), typeof(PasswordResetService), ServiceLifetime.Scoped },
        { typeof(IAdminUserService), typeof(AdminUserService), ServiceLifetime.Scoped },
        { typeof(IProfileService), typeof(ProfileService), ServiceLifetime.Scoped },
        { typeof(IAdminStorageConfigService), typeof(AdminStorageConfigService), ServiceLifetime.Scoped },
        { typeof(StorageConfigRowReader), typeof(StorageConfigRowReader), ServiceLifetime.Scoped },
    };

    [Theory]
    [MemberData(nameof(TypedRegistrations))]
    public void EachArea_RegistersTheImplementationWithItsLifetime(Type service, Type implementation, ServiceLifetime lifetime)
        => EveryArea().Should().ContainSingle(d => d.ServiceType == service)
            .Which.Should().Match<ServiceDescriptor>(d => d.ImplementationType == implementation && d.Lifetime == lifetime);

    [Fact]
    public void AddAuthServices_UsesTheSystemClocks()
    {
        using var provider = AuthServices().BuildServiceProvider();

        provider.GetRequiredService<IClock>().Should().BeSameAs(NodaTime.SystemClock.Instance);
        provider.GetRequiredService<TimeProvider>().Should().BeSameAs(TimeProvider.System);
    }

    [Fact]
    public void AddMediaServices_UsesTheServersTimeZone()
    {
        using var provider = EveryArea().BuildServiceProvider();

        provider.GetRequiredService<DateTimeZone>().Should().BeSameAs(DateTimeZoneProviders.Tzdb.GetSystemDefault());
    }

    [Fact]
    public void AddAuthServices_UnitOfWorkIsTheScopedDbContext()
        => AuthServices().Should().ContainSingle(d => d.ServiceType == typeof(IUnitOfWork))
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);

    // ==========================================================================
    // The migrate command's seeds
    // ==========================================================================

    [Fact]
    public void AddMigrateSeeds_ResolvesTheSeederAndTheResetFromTheDatabaseAlone()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(DatabaseValues()).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDatabase(configuration).AddMigrateSeeds(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IBootstrapSeeder>().Should().BeOfType<BootstrapSeeder>();
        scope.ServiceProvider.GetRequiredService<IBootstrapResetService>().Should().BeOfType<BootstrapResetService>();
        scope.ServiceProvider.GetRequiredService<IPasswordResetService>().Should().BeOfType<PasswordResetService>();
    }

    // ==========================================================================
    // Work items
    // ==========================================================================

    private static ServiceCollection WorkItemServices(Dictionary<string, string?>? values = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values ?? []).Build());
        services.AddWorkItemServices();
        return services;
    }

    [Theory]
    [InlineData(typeof(IWorkItemReader), typeof(EfWorkItemReader))]
    [InlineData(typeof(IWorkItemCanceller), typeof(EfWorkItemCanceller))]
    [InlineData(typeof(IStorageConfigRemovals), typeof(EfStorageConfigRemovals))]
    [InlineData(typeof(IStorageConfigStopper), typeof(EfStorageConfigStopper))]
    [InlineData(typeof(IUserStopper), typeof(EfStorageConfigStopper))]
    [InlineData(typeof(IWorkQueue), typeof(EfWorkQueue))]
    [InlineData(typeof(IProxyOrphanReader), typeof(EfProxyOrphanReader))]
    [InlineData(typeof(IWorkerPresenceReader), typeof(EfWorkerPresenceReader))]
    [InlineData(typeof(IWorkScheduleIntervalReader), typeof(EfWorkScheduleIntervalReader))]
    [InlineData(typeof(IWorkScheduleIntervalRepository), typeof(EfWorkScheduleIntervalRepository))]
    [InlineData(typeof(IWorkScheduleService), typeof(WorkScheduleService))]
    [InlineData(typeof(IWorkScheduleReader), typeof(WorkScheduleReader))]
    public void AddWorkItemServices_RegistersTheScopedImplementation(Type service, Type implementation)
        => WorkItemServices().Should().ContainSingle(d => d.ServiceType == service)
            .Which.Should().Match<ServiceDescriptor>(d => d.ImplementationType == implementation && d.Lifetime == ServiceLifetime.Scoped);

    [Fact]
    public void AddWorkItemServices_RegistersScheduleKeysAsASingleton()
        => WorkItemServices().Should().ContainSingle(d => d.ServiceType == typeof(ScheduleKeys))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);

    [Fact]
    public void AddWorkItemServices_EventIntervalDefaultsToTwoSeconds()
    {
        using var provider = WorkItemServices().BuildServiceProvider();

        provider.GetRequiredService<IOptions<WorkItemEventsSettings>>().Value.IntervalSeconds.Should().Be(2);
    }

    [Fact]
    public void AddWorkItemServices_BindsTheEventIntervalFromConfiguration()
    {
        using var provider = WorkItemServices(new() { ["WorkItemEvents:IntervalSeconds"] = "0.5" }).BuildServiceProvider();

        provider.GetRequiredService<IOptions<WorkItemEventsSettings>>().Value.IntervalSeconds.Should().Be(0.5);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void AddWorkItemServices_RejectsAnEventIntervalThatIsNotPositive(string seconds)
    {
        using var provider = WorkItemServices(new() { ["WorkItemEvents:IntervalSeconds"] = seconds }).BuildServiceProvider();

        var read = () => provider.GetRequiredService<IOptions<WorkItemEventsSettings>>().Value;

        read.Should().Throw<OptionsValidationException>();
    }

    [Fact]
    public void AddWorkItemServices_ValidatesTheEventIntervalAtStartup()
        => WorkItemServices().Should().Contain(d => d.ServiceType == typeof(IAsyncStartupValidator));

    // ==========================================================================
    // Options binding
    // ==========================================================================

    [Theory]
    [InlineData("PasswordPolicy:MaxLength")]
    [InlineData("UsernamePolicy:MaxLength")]
    public void AddAuthServices_PolicyLongerThanAnyCredential_IsRefused(string setting)
    {
        using var provider = AuthServices(Configuration(new() { [setting] = "1025" })).BuildServiceProvider();

        var read = () => (
            provider.GetRequiredService<IOptions<PasswordPolicy>>().Value,
            provider.GetRequiredService<IOptions<UsernamePolicy>>().Value);

        read.Should().Throw<OptionsValidationException>();
    }

    [Fact]
    public void AddAuthServices_PoliciesAtTheLongestCredential_AreAccepted()
    {
        using var provider = AuthServices(Configuration(new()
        {
            ["PasswordPolicy:MaxLength"] = "1024",
            ["UsernamePolicy:MaxLength"] = "1024",
        })).BuildServiceProvider();

        provider.GetRequiredService<IOptions<PasswordPolicy>>().Value.MaxLength.Should().Be(1024);
        provider.GetRequiredService<IOptions<UsernamePolicy>>().Value.MaxLength.Should().Be(1024);
    }

    [Fact]
    public void AddAuthServices_BindsJwtPasswordAndUsernamePolicies()
    {
        using var provider = AuthServices(Configuration(new()
        {
            ["Jwt:AccessTokenMinutes"] = "7",
            ["PasswordPolicy:MinLength"] = "20",
            ["UsernamePolicy:MaxLength"] = "16",
        })).BuildServiceProvider();

        provider.GetRequiredService<IOptions<JwtSettings>>().Value.AccessTokenMinutes.Should().Be(7);
        provider.GetRequiredService<IOptions<PasswordPolicy>>().Value.MinLength.Should().Be(20);
        provider.GetRequiredService<IOptions<UsernamePolicy>>().Value.MaxLength.Should().Be(16);
    }

    [Fact]
    public void AddAuthServices_RefreshCookieLifetimeComesFromJwtRefreshTokenDays()
    {
        using var provider = AuthServices(Configuration(new() { ["Jwt:RefreshTokenDays"] = "9" })).BuildServiceProvider();

        provider.GetRequiredService<AuthCookieSettings>().RefreshTokenDays.Should().Be(9);
    }

    [Fact]
    public void AddAuthServices_MediaCookieLifetimeComesFromJwtAccessTokenMinutes()
    {
        using var provider = AuthServices(Configuration(new() { ["Jwt:AccessTokenMinutes"] = "7" })).BuildServiceProvider();

        provider.GetRequiredService<AuthCookieSettings>().AccessTokenMinutes.Should().Be(7);
    }

    [Fact]
    public void AddAuthServices_LoginFloorComesFromConfiguration()
    {
        var services = AuthServices(Configuration(new() { ["Login:FailureFloorMilliseconds"] = "250" }));
        var time = new FakeTimeProvider();
        services.AddSingleton<TimeProvider>(time);
        using var provider = services.BuildServiceProvider();
        var floor = provider.GetRequiredService<ILoginResponseFloor>();

        var pad = floor.PadAsync(floor.Start(), CancellationToken.None);
        time.Advance(TimeSpan.FromMilliseconds(249));
        var completedEarly = pad.IsCompleted;
        time.Advance(TimeSpan.FromMilliseconds(1));

        completedEarly.Should().BeFalse();
        pad.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public void AddAuthServices_PwnedClientTargetsTheRangeApiWithPadding()
    {
        using var provider = AuthServices().BuildServiceProvider();

        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IPwnedPasswordClient));

        client.BaseAddress.Should().Be(new Uri("https://api.pwnedpasswords.com/"));
        client.DefaultRequestHeaders.GetValues("Add-Padding").Should().Equal("true");
    }

    private sealed class RangeHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("0000000000000000000000000000000000A:1") });
    }

    [Fact]
    public async Task AddAuthServices_PwnedCheck_LogsNothingOfTheRangeItAskedForAsync()
    {
        var logs = new FakeLogCollector();
        var services = AuthServices();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(logs)));
        services.AddHttpClient(nameof(IPwnedPasswordClient)).ConfigurePrimaryHttpMessageHandler(() => new RangeHandler());
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IPwnedPasswordClient>().IsPwnedAsync("correct horse battery", TestContext.Current.CancellationToken);

        logs.GetSnapshot().Should().NotContain(record => record.Message.Contains("range/", StringComparison.Ordinal));
    }

    [Fact]
    public void AddAuthServices_PwnedCheckGivesUpAfterFiveSecondsInTotal()
    {
        using var provider = AuthServices().BuildServiceProvider();

        var resilience = provider.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
            .Get($"{nameof(IPwnedPasswordClient)}-standard");

        resilience.TotalRequestTimeout.Timeout.Should().Be(TimeSpan.FromSeconds(5));
        resilience.AttemptTimeout.Timeout.Should().Be(TimeSpan.FromSeconds(5));
    }

    // ==========================================================================
    // Authentication and authorization
    // ==========================================================================

    [Fact]
    public void AddAuthServices_BearerIsTheDefaultScheme()
    {
        using var provider = AuthServices().BuildServiceProvider();

        provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value.DefaultScheme
            .Should().Be(JwtBearerDefaults.AuthenticationScheme);
    }

    [Fact]
    public void AddAuthServices_ValidatesEveryPartOfTheTokenWithNoClockSkew()
    {
        using var provider = AuthServices().BuildServiceProvider();

        var parameters = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme).TokenValidationParameters;

        parameters.ValidateIssuerSigningKey.Should().BeTrue();
        parameters.ValidateIssuer.Should().BeTrue();
        parameters.ValidateAudience.Should().BeTrue();
        parameters.ValidateLifetime.Should().BeTrue();
        parameters.ClockSkew.Should().Be(TimeSpan.Zero);
        parameters.ValidIssuer.Should().Be("the-issuer");
        parameters.ValidAudience.Should().Be("the-audience");
        parameters.IssuerSigningKey.Should().BeOfType<SymmetricSecurityKey>()
            .Which.Key.Should().Equal(Encoding.UTF8.GetBytes(Secret));
    }

    [Fact]
    public void AddAuthorizationPolicies_AdminRequiresTheIsAdminClaimSetToTrue()
    {
        var services = new ServiceCollection();
        services.AddAuthorizationPolicies();
        using var provider = services.BuildServiceProvider();

        var policy = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value.GetPolicy(AuthPolicies.Admin);

        policy.Should().NotBeNull();
        policy.Requirements.OfType<ClaimsAuthorizationRequirement>().Should().ContainSingle()
            .Which.Should().Match<ClaimsAuthorizationRequirement>(r =>
                r.ClaimType == AppClaimTypes.IsAdmin && r.AllowedValues!.Single() == "true");
    }

    // ==========================================================================
    // Start-up validation
    // ==========================================================================

    private const string ValidSecret = "0123456789abcdef0123456789abcdef";

    private static Func<Task> Start(ServiceProvider provider)
        => async () =>
        {
            await using (provider)
                await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);
        };

    private static Func<Task> StartAuthServices(Dictionary<string, string?> jwt)
        => Start(AuthServices(Configuration(jwt)).BuildServiceProvider());

    [Fact]
    public void AddAuthServices_RegistersWithoutAnyJwtConfiguration()
    {
        var register = () => AuthServices(new ConfigurationBuilder().Build());

        register.Should().NotThrow();
    }

    [Fact]
    public Task AddAuthServices_ValidJwtConfiguration_PassesStartupValidation()
        => StartAuthServices([]).Should().NotThrowAsync();

    [Theory]
    [InlineData("Jwt:Secret", null, "Jwt:Secret configuration is missing.")]
    [InlineData("Jwt:Secret", "", "Jwt:Secret configuration is missing.")]
    [InlineData("Jwt:Issuer", null, "Jwt:Issuer is missing.")]
    [InlineData("Jwt:Issuer", "", "Jwt:Issuer is missing.")]
    [InlineData("Jwt:Audience", null, "Jwt:Audience is missing.")]
    [InlineData("Jwt:Audience", "", "Jwt:Audience is missing.")]
    public async Task AddAuthServices_MissingJwtSetting_FailsAtStart(string key, string? value, string failure)
        => (await StartAuthServices(new() { [key] = value }).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Equal(failure);

    [Theory]
    [InlineData("0")]
    [InlineData("-0.25")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e300")]
    [InlineData("0.005")]
    [InlineData("0.0166")]
    [InlineData("35791.4")]
    public async Task AddAuthServices_AccessTokenLifetimeUnderASecondOrTooLong_FailsAtStart(string minutes)
        => (await StartAuthServices(new() { ["Jwt:AccessTokenMinutes"] = minutes }).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Equal("Jwt:AccessTokenMinutes must give a lifetime of 1 to 2147483 seconds.");

    [Theory]
    [InlineData("0.016666666666666666", 1)]
    [InlineData("35791.383333333333", 2147483)]
    public async Task AddAuthServices_ShortestAndLongestAccessTokenLifetime_Start(string minutes, int seconds)
    {
        await StartAuthServices(new() { ["Jwt:AccessTokenMinutes"] = minutes }).Should().NotThrowAsync();

        await using var provider = AuthServices(Configuration(new() { ["Jwt:AccessTokenMinutes"] = minutes })).BuildServiceProvider();
        ((int)provider.GetRequiredService<IOptions<JwtSettings>>().Value.AccessTokenLifetime.TotalSeconds).Should().Be(seconds);
    }

    [Fact]
    public async Task AddAuthServices_FractionOfAMinute_IsTheLifetimeOfTheTokenAndTheMediaCookie()
    {
        var jwt = new Dictionary<string, string?> { ["Jwt:AccessTokenMinutes"] = "0.25" };
        await StartAuthServices(jwt).Should().NotThrowAsync();
        await using var provider = AuthServices(Configuration(jwt)).BuildServiceProvider();

        Assert.Multiple(() =>
        {
            provider.GetRequiredService<IOptions<JwtSettings>>().Value.AccessTokenLifetime.Should().Be(TimeSpan.FromSeconds(15));
            provider.GetRequiredService<AuthCookieSettings>().AccessTokenMinutes.Should().Be(0.25);
        });
    }

    [Fact]
    public void JwtSettingsValidator_CompleteSettings_Succeeds()
        => new JwtSettingsValidator()
            .Validate(null, new JwtSettings { Secret = ValidSecret, Issuer = "iss", Audience = "aud" })
            .Succeeded.Should().BeTrue();

    [Fact]
    public async Task AddAuthServices_SecretOneByteShortOfMinimum_FailsAtStart()
        => (await StartAuthServices(new() { ["Jwt:Secret"] = ValidSecret[1..] }).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Equal("Jwt:Secret must be at least 32 bytes.");

    [Fact]
    public Task AddAuthServices_SecretOfExactlyThirtyTwoBytes_PassesStartupValidation()
        => StartAuthServices(new() { ["Jwt:Secret"] = ValidSecret }).Should().NotThrowAsync();

    [Fact]
    public Task AddAuthServices_SecretLengthCountedInUtf8Bytes_AcceptsSixteenTwoByteCharacters()
        => StartAuthServices(new() { ["Jwt:Secret"] = new string('é', 16) }).Should().NotThrowAsync();

    [Fact]
    public async Task AddAuthServices_EveryMissingJwtSetting_IsReportedAtOnce()
        => (await StartAuthServices(new() { ["Jwt:Secret"] = null, ["Jwt:Issuer"] = null, ["Jwt:Audience"] = null }).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Equal(
                "Jwt:Secret configuration is missing.", "Jwt:Issuer is missing.", "Jwt:Audience is missing.");

    private static Dictionary<string, string?> DatabaseValues() => new()
    {
        ["POSTGRES_CONNECTION:HOST"] = "db.internal",
        ["POSTGRES_CONNECTION:DBNAME"] = "anichron",
        ["POSTGRES_CONNECTION:USER"] = "app",
        ["POSTGRES_CONNECTION:PASSWORD"] = "pw",
    };

    private static ServiceProvider DatabaseServices(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        services.AddDatabase(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return services.BuildServiceProvider();
    }

    private static Func<Task> StartDatabase(Dictionary<string, string?> values) => Start(DatabaseServices(values));

    [Fact]
    public void AddDatabase_RegistersWithoutAnyConnectionConfiguration()
    {
        var register = () => new ServiceCollection().AddDatabase(new ConfigurationBuilder().Build());

        register.Should().NotThrow();
    }

    [Fact]
    public Task AddDatabase_CompleteConnection_PassesStartupValidation()
        => StartDatabase(DatabaseValues()).Should().NotThrowAsync();

    [Fact]
    public async Task AddDatabase_MissingHost_FailsAtStart()
    {
        var values = DatabaseValues();
        values.Remove("POSTGRES_CONNECTION:HOST");

        (await StartDatabase(values).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Equal("Postgres Host missing");
    }

    [Fact]
    public async Task AddDatabase_NothingConfigured_ReportsEveryMissingSettingAtOnce()
        => (await StartDatabase([]).Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().HaveCount(4);

    // ==========================================================================
    // Database
    // ==========================================================================

    [Fact]
    public void AddDatabase_UsesNpgsqlWithTheConfiguredConnection()
    {
        using var provider = DatabaseServices(DatabaseValues());
        using var scope = provider.CreateScope();

        var database = scope.ServiceProvider.GetRequiredService<AnichronDbContext>().Database;

        database.ProviderName.Should().Be("Npgsql.EntityFrameworkCore.PostgreSQL");
        database.GetConnectionString().Should().Contain("Host=db.internal").And.Contain("Database=anichron");
    }

    [Fact]
    public void AddDatabase_GivesUpConnectingAfterFiveSeconds()
    {
        using var provider = DatabaseServices(DatabaseValues());
        using var scope = provider.CreateScope();

        var connection = scope.ServiceProvider.GetRequiredService<AnichronDbContext>().Database.GetConnectionString();

        new NpgsqlConnectionStringBuilder(connection).Timeout.Should().Be(5);
    }
}
