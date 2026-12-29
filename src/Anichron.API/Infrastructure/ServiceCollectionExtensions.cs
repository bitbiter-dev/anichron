using Anichron.API.Endpoints.Admin;
using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Services.Admin;
using Anichron.API.Settings;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Anichron.Infrastructure.Configuration;
using Anichron.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NodaTime.Serialization.SystemTextJson;
using Npgsql;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Anichron.API.Infrastructure;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddApiProblems()
            => services.AddProblemDetails(options => options.CustomizeProblemDetails = RequestRefusals.DescribeTooLarge)
                .AddExceptionHandler<DatabaseUnavailableHandler>()
                .AddExceptionHandler<PasswordHashingBusyHandler>();

        /// <summary>
        /// The API's JSON: numbers only as numbers, and a request body missing a non-nullable field, or holding <c>null</c> in one,
        /// is a bad request. Instants are ISO strings, and a work result names its kind.
        /// </summary>
        public IServiceCollection AddApiJson()
            => services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
                options.SerializerOptions.RespectNullableAnnotations = true;
                options.SerializerOptions.RespectRequiredConstructorParameters = true;
                options.SerializerOptions.ConfigureForNodaTime(DateTimeZoneProviders.Tzdb);
                options.SerializerOptions.TypeInfoResolver = options.SerializerOptions.TypeInfoResolver!.WithAddedModifier(WorkResultJson.Describe);
            });

        public IServiceCollection AddDatabase(IConfiguration configuration)
        {
            return services.AddDatabaseSettings(configuration).AddDbContext<AnichronDbContext>((provider, options) =>
                options.UseAnichronNpgsql(
                    new NpgsqlConnectionStringBuilder(provider.GetRequiredService<IOptions<DatabaseConnectionSettings>>().Value.ToConnectionString())
                    {
                        Timeout = AppDefaults.Database.ConnectTimeoutSeconds,
                    }.ToString()));
        }

        public IServiceCollection AddForwardedHeadersSupport(IConfiguration configuration)
        {
            var knownProxies = ConfigurationList.Parse(configuration["ForwardedHeaders:KnownProxies"], IPAddress.Parse);
            var knownNetworks = ConfigurationList.Parse(configuration["ForwardedHeaders:KnownNetworks"], System.Net.IPNetwork.Parse);

            services.AddSingleton<UntrustedProxyWarning>();
            return services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;
                foreach (var proxy in knownProxies)
                    options.KnownProxies.Add(proxy);
                foreach (var network in knownNetworks)
                    options.KnownIPNetworks.Add(network);
            });
        }

        public IServiceCollection AddRateLimiting(IConfiguration configuration)
        {
            services.AddOptions<RateLimitSettings>()
                .Bind(configuration.GetSection("RateLimit"))
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitSettings>>((options, settings) =>
            {
                options.AddPolicy(AuthRateLimitPolicies.Sensitive, new SlidingWindowPolicy(
                    settings.Value.SensitivePermitLimit,
                    TimeSpan.FromSeconds(AppDefaults.RateLimit.Sensitive.WindowSeconds),
                    AppDefaults.RateLimit.Sensitive.Segments));

                options.AddPolicy(AuthRateLimitPolicies.Refresh, new SlidingWindowPolicy(
                    settings.Value.RefreshPermitLimit,
                    TimeSpan.FromMinutes(AppDefaults.RateLimit.Refresh.WindowMinutes),
                    AppDefaults.RateLimit.Refresh.Segments));

                options.AddPolicy(MediaRateLimitPolicies.Purges, new SlidingWindowPolicy(
                    AppDefaults.RateLimit.Purges.PermitLimit,
                    TimeSpan.FromSeconds(AppDefaults.RateLimit.Purges.WindowSeconds),
                    AppDefaults.RateLimit.Purges.Segments));
            });

            return services.AddRateLimiter(_ => { });
        }

        public IServiceCollection AddWorkItemServices()
        {
            services.AddOptions<WorkItemEventsSettings>()
                .BindConfiguration("WorkItemEvents")
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddScoped<IWorkItemReader, EfWorkItemReader>();
            services.AddScoped<IWorkItemCanceller, EfWorkItemCanceller>();
            services.AddScoped<IStorageConfigRemovals, EfStorageConfigRemovals>();
            services.AddScoped<IStorageConfigStopper, EfStorageConfigStopper>();
            services.AddScoped<IUserStopper, EfStorageConfigStopper>();
            services.AddScoped<IWorkQueue, EfWorkQueue>();
            services.AddSingleton<QueueableWork>();
            services.AddScoped<IProxyOrphanReader, EfProxyOrphanReader>();
            services.AddScoped<IWorkerPresenceReader, EfWorkerPresenceReader>();
            services.AddScoped<IWorkScheduleIntervalReader, EfWorkScheduleIntervalReader>();
            services.AddScoped<IWorkScheduleIntervalRepository, EfWorkScheduleIntervalRepository>();
            services.AddScoped<IWorkScheduleService, WorkScheduleService>();
            services.AddScoped<IWorkScheduleReader, WorkScheduleReader>();
            services.AddSingleton<ScheduleKeys>();
            return services;
        }

        public IServiceCollection AddCorsPolicy(IConfiguration configuration)
        {
            var allowedOrigins = CorsOrigins.Read(configuration);

            // Always register CORS services so UseCors() is valid in the middleware pipeline.
            services.AddCors(options => CorsOrigins.ConfigureDefaultPolicy(options, allowedOrigins));

            return services;
        }

        public IServiceCollection AddAuthServices(IConfiguration configuration)
        {
            services.AddOptions<JwtSettings>()
                .Bind(configuration.GetSection("Jwt"))
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<JwtSettings>, JwtSettingsValidator>();
            services.AddUserWrites(configuration);
            services.AddSingleton<IJwtFactory, JwtFactory>();
            services.AddScoped<IAccessTokenCheck, AccessTokenCheck>();
            services.AddScoped<IInviteRepository, EfInviteRepository>();
            // Stryker disable once Statement
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<ILoginResponseFloor>(sp => new LoginResponseFloor(
                sp.GetRequiredService<TimeProvider>(),
                TimeSpan.FromMilliseconds(configuration.GetValue(
                    "Login:FailureFloorMilliseconds", AppDefaults.Login.FailureFloorMilliseconds))));
            services.AddScoped<ITokenService, TokenService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IAdminUserService, AdminUserService>();
            services.AddScoped<IProfileService, ProfileService>();

            services.AddSingleton(provider =>
            {
                var jwt = provider.GetRequiredService<IOptions<JwtSettings>>().Value;
                return new AuthCookieSettings
                {
                    AccessTokenMinutes = jwt.AccessTokenMinutes,
                    RefreshTokenDays = jwt.RefreshTokenDays,
                };
            });

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
            services.AddJwtValidation(JwtBearerDefaults.AuthenticationScheme);

            return services;
        }

        /// <summary>What a user reads of their library, and writes about it.</summary>
        public IServiceCollection AddMediaServices()
        {
            services.AddSingleton(DateTimeZoneProviders.Tzdb.GetSystemDefault());
            services.AddScoped<IMediaAssetReadRepository, EfMediaAssetReadRepository>();
            services.AddScoped<IAssetViewReader, EfAssetViewReader>();
            services.AddScoped<ISoftDeletedAssetReader, EfSoftDeletedAssetReader>();
            services.AddScoped<IFlashbackReader, EfFlashbackReader>();
            services.AddScoped<IAssetInteractionWriter, EfAssetInteractionWriter>();
            services.AddScoped<ISeenDayWriter, EfSeenDayWriter>();
            services.AddScoped<ILibraryReader, EfLibraryReader>();
            services.AddScoped<ILibraryVisitWriter, EfLibraryVisitWriter>();
            services.AddSingleton<IProxyStore, ProxyStore>();
            services.AddSingleton<IOriginalStore, OriginalStore>();
            return services;
        }

        public IServiceCollection AddStorageConfigServices()
        {
            services.AddScoped<IUserStorageConfigRepository, EfUserStorageConfigRepository>();
            services.AddScoped<IAdminStorageConfigService, AdminStorageConfigService>();
            services.AddScoped<StorageConfigRowReader>();
            return services;
        }

        public IServiceCollection AddMigrateSeeds(IConfiguration configuration)
        {
            services.AddUserWrites(configuration);
            services.AddTransient<IBootstrapSeeder, BootstrapSeeder>();
            services.AddTransient<IBootstrapResetService, BootstrapResetService>();
            return services;
        }

        private void AddUserWrites(IConfiguration configuration)
        {
            services.AddOptions<PasswordPolicy>().Bind(configuration.GetSection("PasswordPolicy")).ValidateDataAnnotations().ValidateOnStart();
            services.AddOptions<UsernamePolicy>().Bind(configuration.GetSection("UsernamePolicy")).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IGuidFactory, TimeOrderedGuidFactory>();
            services.AddSingleton<IPasswordHasher, Argon2PasswordHasher>();
            services.AddScoped<IUserRepository, EfUserRepository>();
            services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AnichronDbContext>());
            services.AddScoped<IRegistrationValidator, RegistrationValidator>();
            services.AddSingleton<IClock>(SystemClock.Instance);
            services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
            services.AddScoped<ISignInFailures, EfSignInFailures>();
            services.AddScoped<IPasswordResetService, PasswordResetService>();

            services.AddHttpClient<IPwnedPasswordClient, PwnedPasswordClient>(client =>
            {
                client.BaseAddress = new Uri(AppDefaults.Pwned.Url);
                client.DefaultRequestHeaders.Add("Add-Padding", "true");
            }).RemoveAllLoggers().AddStandardResilienceHandler(options =>
            {
                var timeout = TimeSpan.FromSeconds(AppDefaults.Pwned.TimeoutInSeconds);
                options.TotalRequestTimeout.Timeout = timeout;
                options.AttemptTimeout.Timeout = timeout;
            });
        }

        internal IServiceCollection AddJwtValidation(string scheme)
        {
            services.AddOptions<JwtBearerOptions>(scheme)
                .Configure<IOptions<JwtSettings>>((options, jwt) =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.Secret)),
                        ValidateIssuer = true,
                        ValidIssuer = jwt.Value.Issuer,
                        ValidateAudience = true,
                        ValidAudience = jwt.Value.Audience,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero,
                    };
                })
                .PostConfigure(options => options.Events.OnTokenValidated = AccessTokenCheck.Before(options.Events.OnTokenValidated));
            return services;
        }

        public IServiceCollection AddAuthorizationPolicies()
        {
            var mustChangePassword = new MustChangePasswordRequirement();
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, MustChangePasswordResultHandler>();
            return services.AddAuthorization(options =>
            {
                options.DefaultPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .AddRequirements(mustChangePassword)
                    .Build();
                options.FallbackPolicy = options.DefaultPolicy;
                options.AddPolicy(AuthPolicies.Admin,
                    policy => policy.RequireClaim(AppClaimTypes.IsAdmin, "true").AddRequirements(mustChangePassword));
            });
        }

        public IServiceCollection AddApiHealthChecks()
        {
            services.AddHealthChecks()
                    .AddDbContextCheck<AnichronDbContext>("database")
                    .AddCheck<ProxyStorageHealthCheck>("proxyStorage")
                    .AddCheck<OriginalsStorageHealthCheck>("originalsStorage");
            return services;
        }
    }
}
