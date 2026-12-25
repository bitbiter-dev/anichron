using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Crawling;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Crawling;

public sealed class CrawlTests
{
    private static readonly Guid MiraId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IFileIngestionPipeline pipeline = Substitute.For<IFileIngestionPipeline>();
    private readonly IWorkProgress progress = Substitute.For<IWorkProgress>();
    private readonly ISharedContentReporter reporter = Substitute.For<ISharedContentReporter>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly IMissingFileSweep sweep = Substitute.For<IMissingFileSweep>();
    private readonly IIngestionFailureLedger ledger = Substitute.For<IIngestionFailureLedger>();
    private readonly FailingFiles failing = FileIngestionPipelines.NoFailures();
    private readonly FakeLogger<CrawlHandler> logger = new();
    private readonly FakeLogger<EnabledStorageConfigs> activeLogger = new();
    private readonly MockFileSystem proxyFileSystem = new();

    public CrawlTests()
    {
        sweep.SweepAsync(Arg.Any<UserStorageConfig>(), Arg.Any<CrawlRun>(), Arg.Any<CancellationToken>())
            .Returns(new MissingFiles(0, null));
        ledger.LoadAsync(Arg.Any<UserStorageConfig>(), Arg.Any<CancellationToken>()).Returns(failing);
        proxyFileSystem.AddDrive("/", new MockDriveData { AvailableFreeSpace = 4_200_000_000 });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static UserStorageConfig Config(bool isDisabled = false) => new()
    {
        Id = Guid.NewGuid(),
        UserId = MiraId,
        RootPath = "/data/originals/mira",
        IsDisabled = isDisabled,
    };

    private ProxyDisk Disk() => new(proxyFileSystem, Options.Create(new WorkerSettings()));

    private Task<CrawlResult?> RunAsync(Guid configId)
        => new CrawlHandler(
                new EnabledStorageConfigs(configs, activeLogger),
                configs,
                pipeline,
                sweep,
                ledger,
                reporter,
                queue,
                Disk(),
                logger).RunAsync(new CrawlPayload(configId), new WorkRun(Guid.NewGuid(), progress), Ct);

    // ==========================================================================
    // CrawlHandler
    // ==========================================================================

    [Fact]
    public async Task RunAsync_ActiveConfig_CrawlsItAndReturnsTheCountsWithItsDuplicateReportAsync()
    {
        var config = Config();
        var other = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        configs.GetEnabledByUserIdAsync(MiraId, Ct).Returns([config, other]);
        var counted = new CrawlResult(5, 4, 1) { Ingested = 2, SkippedLinks = 6, SkippedUnsupported = 7 };
        var run = new CrawlRun(counted, DuplicateCopies: 2) { SoftDeleted = 1, AutoRestored = 3 };
        pipeline.RunAsync(config, failing, progress, Ct).Returns(run);
        sweep.SweepAsync(config, run, Ct).Returns(new MissingFiles(SoftDeleted: 4, SkippedBecause: null));
        reporter.ReportAsync(config, Arg.Is<IReadOnlyCollection<UserStorageConfig>>(c => c.SequenceEqual(new[] { config, other })), 2, Ct)
            .Returns(new DuplicateCounts(2, 1));

        var result = await RunAsync(config.Id);

        result.Should().Be(new CrawlResult(5, 4, 1)
        {
            Ingested = 2,
            SkippedLinks = 6,
            SkippedUnsupported = 7,
            Duplicates = new DuplicateCounts(2, 1),
            Reconciliation = new ReconciliationCounts(SoftDeleted: 5, AutoRestored: 3, SkippedBecause: null),
        });
        await queue.Received(1).EnqueueAsync(new BurstDetectionPayload(config.Id), null, Ct);
        logger.Collector.GetSnapshot().Should().ContainSingle(e =>
            e.Level == LogLevel.Information && e.Message.Contains("/data/originals/mira"));
        logger.Collector.GetSnapshot().Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task RunAsync_FilesWaitingForSpace_LogsOneWarningWithTheFreeSpaceAndTheirCountAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        pipeline.RunAsync(config, failing, progress, Ct).Returns(new CrawlRun(new CrawlResult(5, 2, 1) { WaitingForSpace = 2 }, 0));

        var result = await RunAsync(config.Id);

        result!.WaitingForSpace.Should().Be(2);
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level >= LogLevel.Warning).Which.Should().Match<FakeLogRecord>(e =>
            e.Level == LogLevel.Warning
            && e.Message == $"2 files of storage config {config.Id} wait for the next crawl: their proxies don't fit on the proxy disk above the reserve (4200000000 bytes free, 5000000000 kept in reserve).");
    }

    [Fact]
    public async Task RunAsync_SweepsBeforeTheDuplicateReportAndTheBurstDetectionAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        var steps = new List<string>();
        pipeline.RunAsync(config, failing, progress, Ct).Returns(new CrawlRun(new CrawlResult(1, 1, 0), 0));
        sweep.SweepAsync(config, Arg.Any<CrawlRun>(), Ct).Returns(_ =>
        {
            steps.Add("sweep");
            return new MissingFiles(0, null);
        });
        reporter.ReportAsync(Arg.Any<UserStorageConfig>(), Arg.Any<IReadOnlyCollection<UserStorageConfig>>(), Arg.Any<int>(), Ct)
            .Returns(_ =>
            {
                steps.Add("report");
                return new DuplicateCounts(0, 0);
            });
        queue.When(q => q.EnqueueAsync(Arg.Any<BurstDetectionPayload>(), null, Ct)).Do(_ => steps.Add("enqueue"));
        ledger.When(l => l.RecordAsync(config, Arg.Any<CrawlRun>(), Arg.Any<MissingFiles>(), Ct)).Do(_ => steps.Add("record"));

        await RunAsync(config.Id);

        steps.Should().Equal("sweep", "record", "report", "enqueue");
    }

    [Fact]
    public async Task RunAsync_RecordsWhatTheCrawlLearnedWithWhatTheSweepDidAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        var run = new CrawlRun(new CrawlResult(1, 0, 1) { SkippedFailing = 2 }, 0);
        pipeline.RunAsync(config, failing, progress, Ct).Returns(run);
        var missing = new MissingFiles(0, MissingFileSkip.EmptyRoot);
        sweep.SweepAsync(config, run, Ct).Returns(missing);

        var result = await RunAsync(config.Id);

        await ledger.Received(1).LoadAsync(config, Ct);
        await ledger.Received(1).RecordAsync(config, run, missing, Ct);
        result.Should().BeOfType<CrawlResult>().Which.SkippedFailing.Should().Be(2);
    }

    [Fact]
    public async Task RunAsync_LogsOneSummaryOfTheReconciliationAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        var run = new CrawlRun(new CrawlResult(3, 3, 0), 0) { SoftDeleted = 1, AutoRestored = 2 };
        pipeline.RunAsync(config, failing, progress, Ct).Returns(run);
        sweep.SweepAsync(config, run, Ct).Returns(new MissingFiles(3, null));

        await RunAsync(config.Id);

        logger.Collector.GetSnapshot().Where(e => e.Message.StartsWith("Reconciled", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Information
                && e.Message == $"Reconciled storage config {config.Id}: 4 soft-deleted, 2 auto-restored.");
    }

    [Fact]
    public async Task RunAsync_SweepSkipped_ReportsAndLogsWhyAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        var run = new CrawlRun(new CrawlResult(0, 0, 0), 0) { AutoRestored = 1 };
        pipeline.RunAsync(config, failing, progress, Ct).Returns(run);
        sweep.SweepAsync(config, run, Ct).Returns(new MissingFiles(0, MissingFileSkip.EmptyRoot));

        var result = await RunAsync(config.Id);

        result.Should().BeOfType<CrawlResult>().Which.Reconciliation
            .Should().Be(new ReconciliationCounts(0, 1, MissingFileSkip.EmptyRoot));
        logger.Collector.GetSnapshot().Where(e => e.Message.StartsWith("Reconciled", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Information
                && e.Message == $"Reconciled storage config {config.Id}: 0 soft-deleted, 1 auto-restored; "
                    + "missing files were not looked for (EmptyRoot).");
    }

    [Fact]
    public void Result_NamesTheSkipReasonInItsJson()
        => WorkJson.SerializeResult(new CrawlResult(0, 0, 0) { Reconciliation = new ReconciliationCounts(0, 0, MissingFileSkip.IncompleteWalk) })
            .Should().Contain("""
                "reconciliation":{"softDeleted":0,"autoRestored":0,"skippedBecause":"IncompleteWalk"}
                """);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task RunAsync_IngestedSomething_EnqueuesItsCompactPreviewsAfterTheBurstDetectionAsync(long ingested, int enqueued)
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        pipeline.RunAsync(config, failing, progress, Ct).Returns(new CrawlRun(new CrawlResult(1, 1, 0) { Ingested = ingested }, 0));
        var steps = new List<string>();
        queue.When(q => q.EnqueueAsync(Arg.Any<BurstDetectionPayload>(), null, Ct)).Do(_ => steps.Add("bursts"));
        queue.When(q => q.EnqueueAsync(CompactPreviewPayload.For(config.Id), null, Ct)).Do(_ => steps.Add("compact"));

        await RunAsync(config.Id);

        string[] expected = ["bursts", .. Enumerable.Repeat("compact", enqueued)];
        steps.Should().Equal(expected);
    }

    [Fact]
    public async Task RunAsync_DuplicateReportFails_LogsItAndStillSucceedsWithoutTheReportAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        pipeline.RunAsync(config, failing, progress, Ct).Returns(new CrawlRun(new CrawlResult(1, 1, 0), 0));
        reporter.ReportAsync(Arg.Any<UserStorageConfig>(), Arg.Any<IReadOnlyCollection<UserStorageConfig>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<DuplicateCounts>(_ => throw new InvalidOperationException("db down"));

        var result = await RunAsync(config.Id);

        result.Should().BeOfType<CrawlResult>().Which.Duplicates.Should().BeNull();
        await queue.Received(1).EnqueueAsync(new BurstDetectionPayload(config.Id), null, Ct);
        logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Error)
            .Which.Should().Match<FakeLogRecord>(e =>
                e.Message == $"Reporting duplicate content for storage config {config.Id} failed."
                && e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task RunAsync_ShutdownDuringTheDuplicateReport_PropagatesAsync()
    {
        var config = Config();
        using var shutdown = new CancellationTokenSource();
        configs.FindByIdAsync(config.Id, shutdown.Token).Returns(config);
        pipeline.RunAsync(config, failing, progress, shutdown.Token).Returns(new CrawlRun(new CrawlResult(1, 1, 0), 0));
        reporter.ReportAsync(Arg.Any<UserStorageConfig>(), Arg.Any<IReadOnlyCollection<UserStorageConfig>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<DuplicateCounts>(_ =>
        {
            shutdown.Cancel();
            throw new OperationCanceledException(shutdown.Token);
        });

        var act = () => new CrawlHandler(
                new EnabledStorageConfigs(configs, activeLogger),
                configs,
                pipeline,
                sweep,
                ledger,
                reporter,
                queue,
                Disk(),
                logger)
            .RunAsync(new CrawlPayload(config.Id), new WorkRun(Guid.NewGuid(), progress), shutdown.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        logger.Collector.GetSnapshot().Should().NotContain(e => e.Level == LogLevel.Error);
        await queue.DidNotReceiveWithAnyArgs().EnqueueAsync<BurstDetectionPayload>(default!, default, Ct);
    }

    [Fact]
    public async Task RunAsync_DisabledConfig_SkipsWithoutCrawlingAsync()
    {
        var config = Config(isDisabled: true);
        configs.FindByIdAsync(config.Id, Ct).Returns(config);

        var result = await RunAsync(config.Id);

        result.Should().BeNull();
        await pipeline.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default!, Ct);
        await queue.DidNotReceiveWithAnyArgs().EnqueueAsync<BurstDetectionPayload>(default!, default, Ct);
        activeLogger.Collector.GetSnapshot().Should().ContainSingle().Which.Message.Should().Be(
            $"Skipping Crawl of storage config {config.Id}: it is missing or disabled.");
    }

    [Fact]
    public async Task RunAsync_ConfigGone_SkipsWithoutCrawlingAsync()
    {
        var result = await RunAsync(Guid.NewGuid());

        result.Should().BeNull();
        await pipeline.DidNotReceiveWithAnyArgs().RunAsync(default!, default!, default!, Ct);
    }

    [Fact]
    public async Task RunAsync_RootMissing_FailsOnlyThisItemByThrowingAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        pipeline.RunAsync(config, failing, progress, Ct)
            .Returns<CrawlRun>(_ => throw new DirectoryNotFoundException("/data/originals/mira"));

        var act = () => RunAsync(config.Id);

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
        await reporter.DidNotReceiveWithAnyArgs().ReportAsync(default!, default!, default, Ct);
        await queue.DidNotReceiveWithAnyArgs().EnqueueAsync<BurstDetectionPayload>(default!, default, Ct);
    }

    [Fact]
    public async Task RunAsync_ShutdownMidCrawl_PropagatesTheCancellationAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        pipeline.RunAsync(config, failing, progress, Ct).Returns<CrawlRun>(_ => throw new OperationCanceledException());

        var act = () => RunAsync(config.Id);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await queue.DidNotReceiveWithAnyArgs().EnqueueAsync<BurstDetectionPayload>(default!, default, Ct);
        await ledger.DidNotReceiveWithAnyArgs().RecordAsync(default!, default!, default!, Ct);
    }

    // ==========================================================================
    // Duplicate copies, through the real pipeline and reporter
    // ==========================================================================

    [Fact]
    public async Task RunAsync_CrawlCancelledAfterCountingACopy_AddsNothingToTheNextCrawlsCopiesAsync()
    {
        var config = Config();
        configs.FindByIdAsync(config.Id, Arg.Any<CancellationToken>()).Returns(config);
        configs.GetEnabledByUserIdAsync(MiraId, Arg.Any<CancellationToken>()).Returns([config]);
        var fileSystem = new MockFileSystem();
        fileSystem.AddEmptyFile("/data/originals/mira/a.jpg");
        fileSystem.AddEmptyFile("/data/originals/mira/b.jpg");
        using var cancel = new CancellationTokenSource();
        var middleware = new ScriptedClassificationMiddleware(
            new ScriptedItem(FileOutcome.DuplicateCopy),
            new ScriptedItem(FileOutcome.Unchanged, Cancels: cancel),
            new ScriptedItem(FileOutcome.DuplicateCopy),
            new ScriptedItem(FileOutcome.Unchanged));
        var realPipeline = FileIngestionPipelines.Build([middleware], fileSystem, new WorkerSettings { MaxConcurrentFiles = 1 });
        var handler = new CrawlHandler(
            new EnabledStorageConfigs(configs, activeLogger), configs, realPipeline, sweep, ledger,
            new SharedContentReporter(Substitute.For<IMediaAssetRepository>(), new FakeLogger<SharedContentReporter>()),
            queue, Disk(), logger);

        var cancelled = () => handler.RunAsync(new CrawlPayload(config.Id), new WorkRun(Guid.NewGuid(), progress), cancel.Token);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        var next = await handler.RunAsync(new CrawlPayload(config.Id), new WorkRun(Guid.NewGuid(), progress), Ct);

        next.Should().BeOfType<CrawlResult>().Which.Duplicates.Should().Be(new DuplicateCounts(1, 0));
    }

    // ==========================================================================
    // Links, through the real pipeline and missing-file sweep
    // ==========================================================================

    [Fact]
    public async Task RunAsync_FolderWithALink_SkipsItCountsItAndStillSoftDeletesWhatIsMissingAsync()
    {
        var kept = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var throughLink = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var removed = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        configs.GetEnabledByUserIdAsync(MiraId, Ct).Returns([config]);
        var fileSystem = new MockFileSystem();
        fileSystem.AddEmptyFile("/data/originals/mira/kept.jpg");
        fileSystem.AddEmptyFile("/data/originals/alice/x.jpg");
        fileSystem.Directory.CreateSymbolicLink("/data/originals/mira/alice", "/data/originals/alice");
        var repository = Substitute.For<IMediaAssetRepository>();
        repository.GetActivePathsAsync(config.Id, Ct)
            .Returns([new AssetPath(kept, "kept.jpg"), new AssetPath(throughLink, "alice/x.jpg"), new AssetPath(removed, "removed.jpg")]);
        repository.SoftDeleteAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<SoftDeleteReason>(), Arg.Any<ArrivalStamp>(), Ct).Returns(2);
        var handler = new CrawlHandler(
            new EnabledStorageConfigs(configs, activeLogger), configs,
            FileIngestionPipelines.Build(
                [new ScriptedClassificationMiddleware(new ScriptedItem(FileOutcome.Unchanged))],
                fileSystem,
                new WorkerSettings { MaxConcurrentFiles = 1 }),
            new MissingFileSweep(repository, new Arrival(Substitute.For<IClock>()), new FakeLogger<MissingFileSweep>()),
            ledger,
            new SharedContentReporter(Substitute.For<IMediaAssetRepository>(), new FakeLogger<SharedContentReporter>()),
            queue, Disk(), logger);

        var result = await handler.RunAsync(new CrawlPayload(config.Id), new WorkRun(Guid.NewGuid(), progress), Ct);

        result.Should().BeOfType<CrawlResult>().Which.Should().Match<CrawlResult>(r => r.Found == 1
            && r.SkippedLinks == 1
            && r.Reconciliation == new ReconciliationCounts(2, 0, null));
        await repository.Received(1).SoftDeleteAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { throughLink, removed })), SoftDeleteReason.Missing, Arg.Any<ArrivalStamp>(), Ct);
    }

    [Fact]
    public async Task RunAsync_LivePhotoSkippedAsFailing_KeepsBothActiveRowsThroughTheSweepAsync()
    {
        var photo = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var video = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var written = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var config = Config();
        configs.FindByIdAsync(config.Id, Ct).Returns(config);
        configs.GetEnabledByUserIdAsync(MiraId, Ct).Returns([config]);
        var fileSystem = new MockFileSystem();
        fileSystem.AddFile("/data/originals/mira/live.heic", new MockFileData([1]) { LastWriteTime = written });
        fileSystem.AddFile("/data/originals/mira/live.mov", new MockFileData([1, 2]) { LastWriteTime = written });
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Instant.FromUtc(2026, 11, 2, 0, 0));
        ledger.LoadAsync(config, Ct).Returns(new FailingFiles(
            new Dictionary<string, IngestionFailure>
            {
                ["live.heic"] = new()
                {
                    StorageConfigId = config.Id,
                    FilePath = "live.heic",
                    Fingerprint = $"1:{written.Ticks}|2:{written.Ticks}",
                    Failures = 2,
                    Reason = "IOException: locked",
                    RetryAfter = Instant.FromUtc(2026, 11, 3, 0, 0),
                },
            },
            clock));
        var repository = Substitute.For<IMediaAssetRepository>();
        repository.GetActivePathsAsync(config.Id, Ct)
            .Returns([new AssetPath(photo, "live.heic", video), new AssetPath(video, "live.mov")]);
        var handler = new CrawlHandler(
            new EnabledStorageConfigs(configs, activeLogger), configs,
            FileIngestionPipelines.Build([], fileSystem, new WorkerSettings { MaxConcurrentFiles = 1 }),
            new MissingFileSweep(repository, new Arrival(Substitute.For<IClock>()), new FakeLogger<MissingFileSweep>()),
            ledger,
            new SharedContentReporter(Substitute.For<IMediaAssetRepository>(), new FakeLogger<SharedContentReporter>()),
            queue, Disk(), logger);

        var result = await handler.RunAsync(new CrawlPayload(config.Id), new WorkRun(Guid.NewGuid(), progress), Ct);

        result.Should().BeOfType<CrawlResult>().Which.Should().Match<CrawlResult>(r => r.Found == 0
            && r.SkippedFailing == 1
            && r.Reconciliation == new ReconciliationCounts(0, 0, null));
        await repository.DidNotReceiveWithAnyArgs().SoftDeleteAsync(default!, default, default!, Ct);
    }

    [Fact]
    public void Result_NamesTheSkippedLinksInItsJson()
        => WorkJson.SerializeResult(new CrawlResult(0, 0, 0) { SkippedLinks = 3 })
            .Should().Contain("\"skippedLinks\":3");

    [Fact]
    public void Result_NamesTheWaitingForSpaceCountInItsJson()
        => WorkJson.SerializeResult(new CrawlResult(0, 0, 0) { WaitingForSpace = 3 })
            .Should().Contain("\"waitingForSpace\":3");

    [Fact]
    public void Result_NamesTheSkippedFailingCountInItsJson()
        => WorkJson.SerializeResult(new CrawlResult(0, 0, 0) { SkippedFailing = 3 })
            .Should().Contain("\"skippedFailing\":3");

    [Fact]
    public void Result_NamesTheIngestedAndSkippedUnsupportedCountsInItsJson()
        => WorkJson.SerializeResult(new CrawlResult(0, 0, 0) { Ingested = 4, SkippedUnsupported = 5 })
            .Should().Contain("\"ingested\":4").And.Contain("\"skippedUnsupported\":5");
}
