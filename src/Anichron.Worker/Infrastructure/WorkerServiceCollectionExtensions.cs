using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Work;
using Anichron.Infrastructure.Configuration;
using Anichron.Worker.Bursts;
using Anichron.Worker.CompactPreviews;
using Anichron.Worker.Crawling;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Maintenance;
using Anichron.Worker.ProxySweeps;
using Anichron.Worker.Purges;
using Anichron.Worker.Settings;
using Anichron.Worker.Startup;
using Anichron.Worker.Work;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Infrastructure;

internal static class WorkerServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        internal IServiceCollection AddWorkerCoreServices()
        {
            services.AddOptions<WorkerSettings>()
                .BindConfiguration("Worker")
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddSingleton<IGuidFactory, TimeOrderedGuidFactory>();
            services.AddSingleton<IClock>(SystemClock.Instance);
            services.AddSingleton(DateTimeZoneProviders.Tzdb);
            services.AddSingleton(DateTimeZoneProviders.Tzdb.GetSystemDefault());
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<WorkerState>();
            services.AddSingleton<WorkerStop>();
            services.AddSingleton<ProcessExit>(Environment.Exit);
            services.AddSingleton<ProcessUserId>(LinuxUser.EffectiveId);
            return services;
        }

        internal IServiceCollection AddWorkerDataServices(IConfiguration configuration)
        {
            services.AddDatabaseSettings(configuration).AddDbContextFactory<AnichronDbContext>((provider, options) =>
                options.UseAnichronNpgsql(provider.GetRequiredService<IOptions<DatabaseConnectionSettings>>().Value.ToConnectionString()));
            services.AddScoped<IUserRepository, EfUserRepository>();
            services.AddScoped<IUserStorageConfigRepository, EfUserStorageConfigRepository>();
            services.AddScoped<IStorageConfigRemovals, EfStorageConfigRemovals>();
            services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
            services.AddScoped<IMediaAssetRepository, EfMediaAssetRepository>();
            services.AddScoped<IBurstRepository, EfBurstRepository>();
            services.AddScoped<IIngestionFailureRepository, EfIngestionFailureRepository>();
            services.AddScoped<IProxyOrphanStore, EfProxyOrphanStore>();
            services.AddScoped<IProxyReferences, EfProxyReferences>();
            services.AddScoped<IAssetPurgeStore, EfAssetPurgeStore>();
            services.AddScoped<EnabledStorageConfigs>();
            services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AnichronDbContext>());
            services.AddScoped<IWorkQueue, EfWorkQueue>();
            services.AddScoped<IWorkScheduleIntervalReader, EfWorkScheduleIntervalReader>();
            services.AddScoped<IWorkItemReader, EfWorkItemReader>();
            services.AddSingleton<IWorkItemStore, EfWorkItemStore>();
            services.AddSingleton<IWorkerPresenceStore, EfWorkerPresenceStore>();
            return services;
        }

        internal IServiceCollection AddWorkQueueServices()
        {
            services.AddSingleton<WorkHandlerRegistry>();
            services.AddWorkHandler<TokenCleanupPayload, TokenCleanupResult, TokenCleanupHandler>();
            services.AddWorkHandler<WorkItemRetentionPayload, WorkItemRetentionResult, WorkItemRetentionHandler>();
            services.AddWorkHandler<CrawlPayload, CrawlResult, CrawlHandler>();
            services.AddWorkHandler<BurstDetectionPayload, BurstDetectionResult, BurstDetectionHandler>();
            services.AddWorkHandler<CompactPreviewPayload, CompactPreviewResult, CompactPreviewHandler>();
            services.AddWorkHandler<ProxySweepPayload, ProxySweepResult, ProxySweepHandler>();
            services.AddWorkHandler<ProxyDeletionPayload, ProxyDeletionResult, ProxyDeletionHandler>();
            services.AddWorkHandler<AssetPurgePayload, AssetPurgeResult, AssetPurgeHandler>();
            return services;
        }

        private void AddWorkHandler<TPayload, TResult, THandler>()
            where TPayload : IWorkPayload<TResult>
            where TResult : WorkResult
            where THandler : class, IWorkHandler<TPayload, TResult>
        {
            services.AddScoped<IWorkHandler<TPayload, TResult>, THandler>();
            services.AddSingleton(WorkHandlerRegistration.For<TPayload, TResult>());
            if (WorkPayloads.IsPerConfig(typeof(TPayload)))
                services.AddSingleton(typeof(IWorkScheduleSource), typeof(StorageConfigSchedules<>).MakeGenericType(typeof(TPayload)));
            else if (typeof(TPayload).IsAssignableTo(typeof(IPeriodicPayload)))
                services.AddSingleton<IWorkScheduleSource>(new WorkSchedule<TPayload>((TPayload)WorkPayloads.SingleOf(typeof(TPayload))));
        }

        internal IServiceCollection AddIngestionServices()
        {
            services.AddSingleton<IFileSystem, FileSystem>();
            services.AddSingleton<IOriginalFiles, ProcOriginalFiles>();
            services.AddSingleton<ILivePhotoLinker, LivePhotoLinker>();
            services.AddSingleton<CrawlExclusions>();
            services.AddSingleton<IFileIngestionPipeline, FileIngestionPipeline>();
            services.AddScoped<ISharedContentReporter, SharedContentReporter>();
            services.AddScoped<IMissingFileSweep, MissingFileSweep>();
            services.AddScoped<IIngestionFailureLedger, IngestionFailureLedger>();
            services.AddSingleton<IOriginalPhotoReader, OriginalPhotoReader>();
            services.AddScoped<IThumbnailMatcher, OrbThumbnailMatcher>();
            services.AddSingleton<IProxyDirectoryStrategy, TwoLevelHexShardStrategy>();
            services.AddSingleton<ProxyStagingWriter>();
            services.AddSingleton<ProxyDisk>();
            services.AddSingleton<ProxyAdmission>();
            services.AddScoped<ProxyFileRemover>();
            services.AddImageProxyServices();
            services.AddVideoProxyServices();
            services.AddScoped<PairedMovResolver>();
            services.AddScoped<PairedMovProxyWriter>();
            services.AddScoped<IngestionSaver>();
            services.AddScoped<IngestionClassifier>();
            services.AddScoped<LivePhotoPairer>();
            services.AddSingleton<SeenInStorage>();
            services.AddSingleton<Arrival>();
            services.AddScoped<StoredContent>();
            services.AddSingleton<CaptureZones>();
            services.AddScoped<KnownFileReconciler>();
            services.AddScoped<IOutcomeWriter, NewContentWriter>();
            services.AddScoped<IOutcomeWriter, ContentChangedWriter>();
            services.AddScoped<IIngestionMiddleware, LoggingMiddleware>();
            services.AddScoped<IIngestionMiddleware, ContentHashingMiddleware>();
            services.AddScoped<IIngestionMiddleware, ClassificationMiddleware>();
            services.AddScoped<IIngestionMiddleware, MetadataExtractionMiddleware>();
            services.AddScoped<IIngestionMiddleware, ProxySpaceMiddleware>();
            services.AddScoped<IIngestionMiddleware, ImageProxyMiddleware>();
            services.AddScoped<IIngestionMiddleware, VideoProxyMiddleware>();
            services.AddScoped<IIngestionMiddleware, PersistenceMiddleware>();
            services.AddScoped<IIngestionPipelineRunner, IngestionPipelineRunner>();
            return services;
        }

        private void AddVideoProxyServices()
        {
            services.AddSingleton<IProcessLauncher, SystemProcessLauncher>();
            services.AddSingleton<IVideoProcessor, FfmpegVideoProcessor>();
            services.AddSingleton<IVideoFrameExtractor, FfmpegFrameExtractor>();
            services.AddSingleton<IVideoProxyGenerator, WebVideoGenerator>();
        }

        private void AddImageProxyServices()
        {
            services.AddSingleton<PictureMemory>();
            services.AddSingleton<IUprightImageDecoder, MagickImageDecoder>();
            services.AddSingleton<IUprightImageSource, UprightImageSource>();
            services.AddSingleton<IImageProcessor, MagickImageProcessor>();
            services.AddSingleton<IImageProxyGenerator, ThumbnailGenerator>();
            services.AddSingleton<IImageProxyGenerator, FullPreviewGenerator>();
            services.AddSingleton<BlurhashEncoder>();
            services.AddSingleton<ICompactPreviewEncoder, MagickCompactPreviewEncoder>();
        }

        internal IServiceCollection AddWorkerHostedServices()
        {
            services.AddHostedService<ProxyRootCheck>();
            services.AddHostedService<WorkerInitializer>();
            services.AddHostedService<WorkerPresenceBeat>();
            services.AddHostedService<WorkScheduler>();
            services.AddHostedService<WorkExecutor>();
            return services;
        }
    }
}
