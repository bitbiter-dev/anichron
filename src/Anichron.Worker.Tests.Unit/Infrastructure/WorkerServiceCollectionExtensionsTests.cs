using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Time;
using Anichron.Worker.Bursts;
using Anichron.Worker.CompactPreviews;
using Anichron.Worker.Crawling;
using Anichron.Worker.Infrastructure;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Maintenance;
using Anichron.Worker.ProxySweeps;
using Anichron.Worker.Purges;
using Anichron.Worker.Settings;
using Anichron.Worker.Startup;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NodaTime;
using System.Globalization;
using System.IO.Abstractions;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Infrastructure;

public sealed class WorkerServiceCollectionExtensionsTests
{
    // ==========================================================================
    // AddWorkerCoreServices
    // ==========================================================================

    [Fact]
    public void AddWorkerCoreServices_RegistersGuidFactory_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddWorkerCoreServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IGuidFactory) &&
            d.ImplementationType == typeof(TimeOrderedGuidFactory) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddWorkerCoreServices_RegistersClock_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddWorkerCoreServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IClock) &&
            d.ImplementationInstance is SystemClock &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddWorkerCoreServices_RegistersWorkerState_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddWorkerCoreServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(WorkerState) &&
            d.ImplementationType == typeof(WorkerState) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddWorkerCoreServices_RegistersWorkerStop_AsSingleton()
        => new ServiceCollection().AddWorkerCoreServices().Should().ContainSingle(d =>
            d.ServiceType == typeof(WorkerStop) &&
            d.ImplementationType == typeof(WorkerStop) &&
            d.Lifetime == ServiceLifetime.Singleton);

    [Fact]
    public void AddWorkerCoreServices_EndsTheProcessThroughEnvironmentExit()
        => new ServiceCollection().AddWorkerCoreServices().Should().ContainSingle(d => d.ServiceType == typeof(ProcessExit))
            .Which.ImplementationInstance.Should().Be((ProcessExit)Environment.Exit);

    [Fact]
    public async Task AddWorkerCoreServices_TheProcessUserIsTheUidTheProcessRunsAsAsync()
    {
        var id = await new SystemProcessLauncher()
            .RunAsync("/bin/sh", ["-c", "id -u"], TestContext.Current.CancellationToken)
            .WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);
        await using var provider = new ServiceCollection().AddWorkerCoreServices().BuildServiceProvider();

        var uid = provider.GetRequiredService<ProcessUserId>()();

        uid.ToString(CultureInfo.InvariantCulture).Should().Be(Encoding.ASCII.GetString(id.StandardOutput).Trim());
    }

    // ==========================================================================
    // AddIngestionServices — middleware
    // ==========================================================================

    [Fact]
    public void AddIngestionServices_RegistersEightMiddlewares_AsScoped()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Count(d =>
            d.ServiceType == typeof(IIngestionMiddleware) &&
            d.Lifetime == ServiceLifetime.Scoped)
        .Should().Be(8);
    }

    [Fact]
    public void AddIngestionServices_RegistersPipelineRunner_AsScoped()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IIngestionPipelineRunner) &&
            d.ImplementationType == typeof(IngestionPipelineRunner) &&
            d.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void AddIngestionServices_RegistersCrawlExclusions_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(CrawlExclusions) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    // ==========================================================================
    // AddIngestionServices — proxy generators
    // ==========================================================================

    [Fact]
    public void AddIngestionServices_RegistersTwoImageProxyGenerators_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Count(d =>
            d.ServiceType == typeof(IImageProxyGenerator) &&
            d.Lifetime == ServiceLifetime.Singleton)
        .Should().Be(2);
    }

    [Fact]
    public void AddIngestionServices_RegistersTheBlurhashEncoder_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(BlurhashEncoder) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddIngestionServices_RegistersTheCompactPreviewEncoder_AsSingleton()
        => new ServiceCollection().AddIngestionServices().Should().ContainSingle(d =>
            d.ServiceType == typeof(ICompactPreviewEncoder)
            && d.ImplementationType == typeof(MagickCompactPreviewEncoder)
            && d.Lifetime == ServiceLifetime.Singleton);

    [Fact]
    public void AddIngestionServices_RegistersOneVideoProxyGenerator_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IVideoProxyGenerator) &&
            d.ImplementationType == typeof(WebVideoGenerator) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    // ==========================================================================
    // AddIngestionServices — infrastructure
    // ==========================================================================

    [Fact]
    public void AddIngestionServices_RegistersFileSystem_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IFileSystem) &&
            d.ImplementationType == typeof(FileSystem) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddIngestionServices_RegistersProxyDirectoryStrategy_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(IProxyDirectoryStrategy) &&
            d.ImplementationType == typeof(TwoLevelHexShardStrategy) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddIngestionServices_RegistersProxyFileRemover_AsScoped()
        => new ServiceCollection().AddIngestionServices().Should().ContainSingle(d =>
            d.ServiceType == typeof(ProxyFileRemover) && d.Lifetime == ServiceLifetime.Scoped);

    [Fact]
    public void AddIngestionServices_RegistersProxyStagingWriter_AsSingleton()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d =>
            d.ServiceType == typeof(ProxyStagingWriter) &&
            d.Lifetime == ServiceLifetime.Singleton);
    }

    // ==========================================================================
    // AddWorkerHostedServices
    // ==========================================================================

    [Fact]
    public void AddWorkerHostedServices_ChecksTheProxyRootThenInitializesThenBeatsThenRunsTheWorkQueue()
    {
        var services = new ServiceCollection();

        services.AddWorkerHostedServices();

        services.Where(d => d.ServiceType == typeof(IHostedService)).Select(d => d.ImplementationType).Should().Equal(
            typeof(ProxyRootCheck), typeof(WorkerInitializer), typeof(WorkerPresenceBeat), typeof(WorkScheduler), typeof(WorkExecutor));
    }

    // ==========================================================================
    // AddWorkQueueServices
    // ==========================================================================

    [Fact]
    public void AddWorkQueueServices_RegistersEachKindsHandlerAsScoped()
    {
        var services = new ServiceCollection();

        services.AddWorkQueueServices();

        services.Where(d => d.Lifetime == ServiceLifetime.Scoped)
            .Select(d => (d.ServiceType, d.ImplementationType)).Should().BeEquivalentTo([
                (typeof(IWorkHandler<TokenCleanupPayload, TokenCleanupResult>), typeof(TokenCleanupHandler)),
                (typeof(IWorkHandler<WorkItemRetentionPayload, WorkItemRetentionResult>), typeof(WorkItemRetentionHandler)),
                (typeof(IWorkHandler<CrawlPayload, CrawlResult>), typeof(CrawlHandler)),
                (typeof(IWorkHandler<BurstDetectionPayload, BurstDetectionResult>), typeof(BurstDetectionHandler)),
                (typeof(IWorkHandler<ProxySweepPayload, ProxySweepResult>), typeof(ProxySweepHandler)),
                (typeof(IWorkHandler<ProxyDeletionPayload, ProxyDeletionResult>), typeof(ProxyDeletionHandler)),
                (typeof(IWorkHandler<AssetPurgePayload, AssetPurgeResult>), typeof(AssetPurgeHandler)),
                (typeof(IWorkHandler<CompactPreviewPayload, CompactPreviewResult>), typeof(CompactPreviewHandler)),
            ]);
    }

    [Fact]
    public async Task AddWorkQueueServices_SchedulesEachPeriodicKindUnderItsScheduleKeyAsync()
    {
        var config = new UserStorageConfig
        {
            Id = Guid.Parse("77777777-7777-7777-7777-777777777777"),
            UserId = Guid.Parse("66666666-6666-6666-6666-666666666666"),
            RootPath = "/data/originals/mira",
        };
        var configs = Substitute.For<IUserStorageConfigRepository>();
        configs.GetAllEnabledAsync(Arg.Any<CancellationToken>()).Returns([config]);
        await using var provider = new ServiceCollection()
            .AddSingleton(new WorkerState()).AddSingleton(configs).AddWorkQueueServices().BuildServiceProvider();
        var schedules = new List<IWorkSchedule>();

        foreach (var source in provider.GetServices<IWorkScheduleSource>())
            schedules.AddRange(await source.SchedulesAsync(provider, TestContext.Current.CancellationToken));

        var keys = new ScheduleKeys();
        schedules.Select(s => (s.Kind, s.DedupKey)).Should().BeEquivalentTo(
            WorkPayloads.PeriodicIn(typeof(IWorkPayload).Assembly).Select(WorkPayloads.KindOf)
                .Select(kind => (kind, keys.IsPerConfig(kind) ? keys.For(kind, config.Id) : keys.For(kind))));
    }

    [Fact]
    public void AddWorkQueueServices_RegistersEveryScheduleSourceAsASingleton()
        => new ServiceCollection().AddWorkQueueServices()
            .Where(d => d.ServiceType == typeof(IWorkScheduleSource))
            .Should().NotBeEmpty().And.OnlyContain(d => d.Lifetime == ServiceLifetime.Singleton);

    [Fact]
    public void AddWorkQueueServices_RegistersTheRegistryAsASingleton()
        => new ServiceCollection().AddWorkQueueServices()
            .Should().ContainSingle(d => d.ServiceType == typeof(WorkHandlerRegistry))
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);

    [Fact]
    public void TheWholeWorker_ResolvesEveryHostedServiceWithACompleteKindRegistry()
    {
        var services = DataServices();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton(Substitute.For<IHostApplicationLifetime>());
        services.AddLogging();
        services.AddWorkerCoreServices().AddIngestionServices().AddWorkQueueServices().AddWorkerHostedServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        var hosted = provider.GetServices<IHostedService>();

        hosted.Should().HaveCount(5);
        provider.GetRequiredService<WorkHandlerRegistry>().Should().NotBeNull();
        using var scope = provider.CreateScope();
        provider.GetServices<WorkHandlerRegistration>().Select(r => r.Kind).Should().BeEquivalentTo(Enum.GetValues<WorkKind>());
        foreach (var registration in provider.GetServices<WorkHandlerRegistration>())
        {
            scope.ServiceProvider.GetRequiredService(
                typeof(IWorkHandler<,>).MakeGenericType(registration.PayloadType, WorkResults.ByKind()[registration.Kind]));
        }
    }

    // ==========================================================================
    // Remaining registrations
    // ==========================================================================

    public static TheoryData<Type, Type, ServiceLifetime> IngestionRegistrations => new()
    {
        { typeof(ILivePhotoLinker), typeof(LivePhotoLinker), ServiceLifetime.Singleton },
        { typeof(IFileIngestionPipeline), typeof(FileIngestionPipeline), ServiceLifetime.Singleton },
        { typeof(ISharedContentReporter), typeof(SharedContentReporter), ServiceLifetime.Scoped },
        { typeof(PairedMovResolver), typeof(PairedMovResolver), ServiceLifetime.Scoped },
        { typeof(PairedMovProxyWriter), typeof(PairedMovProxyWriter), ServiceLifetime.Scoped },
        { typeof(IngestionSaver), typeof(IngestionSaver), ServiceLifetime.Scoped },
        { typeof(IngestionClassifier), typeof(IngestionClassifier), ServiceLifetime.Scoped },
        { typeof(LivePhotoPairer), typeof(LivePhotoPairer), ServiceLifetime.Scoped },
        { typeof(KnownFileReconciler), typeof(KnownFileReconciler), ServiceLifetime.Scoped },
        { typeof(IThumbnailMatcher), typeof(OrbThumbnailMatcher), ServiceLifetime.Scoped },
        { typeof(IProcessLauncher), typeof(SystemProcessLauncher), ServiceLifetime.Singleton },
        { typeof(IVideoProcessor), typeof(FfmpegVideoProcessor), ServiceLifetime.Singleton },
        { typeof(IVideoFrameExtractor), typeof(FfmpegFrameExtractor), ServiceLifetime.Singleton },
        { typeof(IImageProcessor), typeof(MagickImageProcessor), ServiceLifetime.Singleton },
        { typeof(PictureMemory), typeof(PictureMemory), ServiceLifetime.Singleton },
        { typeof(IUprightImageDecoder), typeof(MagickImageDecoder), ServiceLifetime.Singleton },
        { typeof(IUprightImageSource), typeof(UprightImageSource), ServiceLifetime.Singleton },
    };

    [Theory]
    [MemberData(nameof(IngestionRegistrations))]
    public void AddIngestionServices_RegistersTheImplementationWithItsLifetime(Type service, Type implementation, ServiceLifetime lifetime)
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        services.Should().ContainSingle(d => d.ServiceType == service)
            .Which.Should().Match<ServiceDescriptor>(d => d.ImplementationType == implementation && d.Lifetime == lifetime);
    }

    [Fact]
    public void AddIngestionServices_RegistersAScopedWriterForEveryOutcomeThatNeedsProcessing()
    {
        var services = new ServiceCollection();

        services.AddIngestionServices();

        var writers = services.Where(d => d.ServiceType == typeof(IOutcomeWriter)).ToList();
        writers.Select(d => d.ImplementationType).Should().BeEquivalentTo([typeof(NewContentWriter), typeof(ContentChangedWriter)]);
        writers.Should().OnlyContain(d => d.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void AddWorkerCoreServices_RegistersTheSystemTimeProvider()
    {
        var services = new ServiceCollection();

        services.AddWorkerCoreServices();

        services.Should().ContainSingle(d => d.ServiceType == typeof(TimeProvider))
            .Which.ImplementationInstance.Should().BeSameAs(TimeProvider.System);
    }

    [Fact]
    public void AddWorkerCoreServices_UsesTheHostsTimeZoneAsTheLibrarysZone()
    {
        var services = new ServiceCollection();

        services.AddWorkerCoreServices();

        services.Should().ContainSingle(d => d.ServiceType == typeof(DateTimeZone))
            .Which.ImplementationInstance.Should().BeSameAs(DateTimeZoneProviders.Tzdb.GetSystemDefault());
    }

    [Fact]
    public void AddWorkerCoreServices_BindsWorkerSettingsFromTheWorkerSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Worker:MaxConcurrentFiles"] = "9" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);

        services.AddWorkerCoreServices();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<WorkerSettings>>().Value.MaxConcurrentFiles.Should().Be(9);
    }

    public static TheoryData<Type, Type> DataRegistrations => new()
    {
        { typeof(IUserRepository), typeof(EfUserRepository) },
        { typeof(IUserStorageConfigRepository), typeof(EfUserStorageConfigRepository) },
        { typeof(IStorageConfigRemovals), typeof(EfStorageConfigRemovals) },
        { typeof(IRefreshTokenRepository), typeof(EfRefreshTokenRepository) },
        { typeof(IMediaAssetRepository), typeof(EfMediaAssetRepository) },
        { typeof(IBurstRepository), typeof(EfBurstRepository) },
        { typeof(IProxyOrphanStore), typeof(EfProxyOrphanStore) },
        { typeof(IProxyReferences), typeof(EfProxyReferences) },
        { typeof(IAssetPurgeStore), typeof(EfAssetPurgeStore) },
        { typeof(EnabledStorageConfigs), typeof(EnabledStorageConfigs) },
        { typeof(IWorkQueue), typeof(EfWorkQueue) },
        { typeof(IWorkScheduleIntervalReader), typeof(EfWorkScheduleIntervalReader) },
        { typeof(IWorkItemReader), typeof(EfWorkItemReader) },
    };

    [Fact]
    public void AddWorkerDataServices_RegistersTheWorkItemStoreAsASingleton()
        => DataServices().Should().ContainSingle(d => d.ServiceType == typeof(IWorkItemStore))
            .Which.Should().Match<ServiceDescriptor>(d =>
                d.ImplementationType == typeof(EfWorkItemStore) && d.Lifetime == ServiceLifetime.Singleton);

    [Fact]
    public void AddWorkerDataServices_RegistersThePresenceStoreAsASingleton()
        => DataServices().Should().ContainSingle(d => d.ServiceType == typeof(IWorkerPresenceStore))
            .Which.Should().Match<ServiceDescriptor>(d =>
                d.ImplementationType == typeof(EfWorkerPresenceStore) && d.Lifetime == ServiceLifetime.Singleton);

    [Fact]
    public void AddWorkerDataServices_ContextFactoryCreatesNpgsqlContexts()
    {
        using var provider = DataServices().BuildServiceProvider();

        using var context = provider.GetRequiredService<IDbContextFactory<AnichronDbContext>>().CreateDbContext();

        context.Database.GetConnectionString().Should().Contain("Host=db.internal");
    }

    private static Dictionary<string, string?> DatabaseValues() => new()
    {
        ["POSTGRES_CONNECTION:HOST"] = "db.internal",
        ["POSTGRES_CONNECTION:DBNAME"] = "anichron",
        ["POSTGRES_CONNECTION:USER"] = "worker",
        ["POSTGRES_CONNECTION:PASSWORD"] = "pw",
    };

    private static ServiceCollection DataServices() => DataServices(DatabaseValues());

    private static ServiceCollection DataServices(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection();
        services.AddWorkerDataServices(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return services;
    }

    [Fact]
    public async Task AddWorkerDataServices_TwoDatabaseSettingsMissing_NamesBothAtStart()
    {
        var values = DatabaseValues();
        values.Remove("POSTGRES_CONNECTION:DBNAME");
        values.Remove("POSTGRES_CONNECTION:USER");
        await using var provider = DataServices(values).BuildServiceProvider();

        var start = () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<OptionsValidationException>()).Which.Failures.Should().Equal(
            "Postgres Database name missing",
            "Configuration value for USER or secret file USER_FILE not found.");
    }

    [Theory]
    [MemberData(nameof(DataRegistrations))]
    public void AddWorkerDataServices_RegistersTheRepositoryAsScoped(Type service, Type implementation)
        => DataServices().Should().ContainSingle(d => d.ServiceType == service)
            .Which.Should().Match<ServiceDescriptor>(d => d.ImplementationType == implementation && d.Lifetime == ServiceLifetime.Scoped);

    [Fact]
    public void AddWorkerDataServices_UnitOfWorkIsTheScopedDbContextOnNpgsql()
    {
        using var provider = DataServices().BuildServiceProvider();
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<AnichronDbContext>();

        scope.ServiceProvider.GetRequiredService<IUnitOfWork>().Should().BeSameAs(context);
        context.Database.ProviderName.Should().Be("Npgsql.EntityFrameworkCore.PostgreSQL");
        context.Database.GetConnectionString().Should().Contain("Host=db.internal");
    }
}
