using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Crawling;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.Files;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Crawling;

public sealed class FileIngestionPipelineTests
{
    private static IWorkProgress NoProgress => Substitute.For<IWorkProgress>();

    private static UserStorageConfig MakeConfig(string rootPath = "/data/originals/mira") => new()
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        RootPath = rootPath,
    };

    private sealed class TestFixture
    {
        public MockFileSystem FileSystem { get; } = new();
        public List<IngestionContext> ProcessedContexts { get; } = [];
        public FakeLogger<FileIngestionPipeline> Logger { get; } = new();
        public IFileSystem? RealFileSystem { get; init; }

        public string ExcludedDirectories { get; init; } = string.Empty;

        public FakeOriginalFiles Originals => field ??= new(RealFileSystem ?? FileSystem);
        public string? UnreadableDirectory { get; init; }

        private IFileSystem CrawlFileSystem()
        {
            if (RealFileSystem is not null)
                return RealFileSystem;
            if (UnreadableDirectory is null)
                return FileSystem;

            var directory = Substitute.For<IDirectory>();
            directory.EnumerateFiles(Arg.Any<string>()).Returns(call => Readable(call.Arg<string>()).EnumerateFiles(call.Arg<string>()));
            directory.EnumerateDirectories(Arg.Any<string>())
                .Returns(call => Readable(call.Arg<string>()).EnumerateDirectories(call.Arg<string>()));
            var fileSystem = Substitute.For<IFileSystem>();
            fileSystem.Directory.Returns(directory);
            fileSystem.Path.Returns(FileSystem.Path);
            fileSystem.FileInfo.Returns(FileSystem.FileInfo);
            return fileSystem;

            IDirectory Readable(string path)
                => path == UnreadableDirectory
                    ? throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.")
                    : FileSystem.Directory;
        }

        public FileIngestionPipeline Build(int maxConcurrentFiles = 2)
        {
            var capturingMiddleware = Substitute.For<IIngestionMiddleware>();
            capturingMiddleware.Order.Returns(10);
            capturingMiddleware.CanInvoke(Arg.Any<IngestionContext>()).Returns(true);
            capturingMiddleware.InvokeAsync(
                    Arg.Any<IngestionContext>(),
                    Arg.Any<IngestionDelegate>(),
                    Arg.Any<CancellationToken>())
                .Returns(callInfo =>
                {
                    lock (ProcessedContexts)
                        ProcessedContexts.Add(callInfo.ArgAt<IngestionContext>(0));
                    return Task.CompletedTask;
                });

            return BuildWithMiddlewares([capturingMiddleware], maxConcurrentFiles);
        }

        public FileIngestionPipeline BuildWithMiddlewares(
            IEnumerable<IIngestionMiddleware> middlewares,
            int maxConcurrentFiles = 2)
            => FileIngestionPipelines.Build(
                middlewares,
                FileSystem,
                new WorkerSettings { MaxConcurrentFiles = maxConcurrentFiles, ExcludedDirectories = ExcludedDirectories },
                CrawlFileSystem(),
                Logger,
                Originals);
    }

    // ==========================================================================
    // Exclusions
    // ==========================================================================

    private static IEnumerable<string> ProcessedRelativePaths(TestFixture fixture)
        => fixture.ProcessedContexts.Select(c => c.Item.RelativePath).Order(StringComparer.Ordinal);

    [Fact]
    public async Task RunAsync_NasSystemFoldersAndDotFiles_OnlyRealPhotosAreProcessedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/IMG_0002.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/@eaDir/IMG_0001.jpg/SYNOPHOTO_THUMB_XL.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/@eaDir/IMG_0002.jpg/SYNOPHOTO_THUMB_M.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/#recycle/old.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/.hidden/x.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/._IMG_0001.jpg", new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("2024/IMG_0002.jpg", "IMG_0001.jpg");
    }

    [Fact]
    public async Task RunAsync_ConfiguredExcludedDirectory_IsSkippedAsync()
    {
        var fixture = new TestFixture { ExcludedDirectories = "Lightroom Previews" };
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/Lightroom Previews/preview.jpg", new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("IMG_0001.jpg");
    }

    [Fact]
    public async Task RunAsync_RefusedRoot_FailsNamingTheFolderTheUidAndTheDocsAsync()
    {
        var fixture = new TestFixture { UnreadableDirectory = "/data/originals/mira" };
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.jpg", new MockFileData([]));

        var run = () => fixture.Build().RunAsync(MakeConfig(), NoProgress, TestContext.Current.CancellationToken);

        (await run.Should().ThrowAsync<UnauthorizedAccessException>())
            .WithMessage(
                "The Worker runs as uid 4242, which may not read the storage root /data/originals/mira. "
                + "docs/self-hosting.md, \"Storage\", says how to give it access.")
            .WithInnerException<UnauthorizedAccessException>()
            .WithMessage("Access to the path '/data/originals/mira' is denied.");
        fixture.ProcessedContexts.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_UnreadableSubfolder_IsSkippedAndTheCrawlContinuesAsync()
    {
        var fixture = new TestFixture { UnreadableDirectory = "/data/originals/mira/locked" };
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/locked/IMG_0002.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/zz-after/IMG_0003.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/aa-before/IMG_0004.jpg", new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("IMG_0001.jpg", "aa-before/IMG_0004.jpg", "zz-after/IMG_0003.jpg");
    }

    [Fact]
    public async Task RunAsync_RootWhoseOwnNameIsExcluded_IsStillCrawledAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/Photos Library.photoslibrary/IMG_0001.jpg", new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig("/data/originals/mira/Photos Library.photoslibrary"), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("IMG_0001.jpg");
    }

    [Fact]
    public async Task RunAsync_LivePhotoInNestedFolderNextToEaDir_IsStillPairedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/2024/06/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/06/IMG_0001.MOV", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/06/@eaDir/IMG_0001.HEIC/SYNOPHOTO_THUMB_XL.jpg", new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle()
            .Which.Item.Should().BeOfType<LivePhotoPairItem>();
    }

    // ==========================================================================
    // Live Photo pairing — producer
    // ==========================================================================

    [Fact]
    public async Task RunAsync_HeicWithMatchingMovSibling_EnqueuesLivePhotoPairItemAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.MOV", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle()
            .Which.Item.Should().BeOfType<LivePhotoPairItem>();
    }

    [Fact]
    public async Task RunAsync_HeicWithMatchingMovSibling_PairItemContainsCorrectPathsAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.MOV", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        var pair = fixture.ProcessedContexts.Single().Item.Should()
            .BeOfType<LivePhotoPairItem>().Subject;
        pair.AbsolutePath.Should().Be("/data/originals/mira/IMG_0001.HEIC");
        pair.MovAbsolutePath.Should().Be("/data/originals/mira/IMG_0001.MOV");
    }

    [Fact]
    public async Task RunAsync_SecondVideoThatDiffersOnlyInCase_IsIngestedAloneAsync()
    {
        var fixture = new TestFixture();
        foreach (var name in new[] { "clip.HEIC", "clip.MOV", "clip.mov" })
            fixture.FileSystem.AddFile("/data/originals/mira/" + name, new MockFileData([]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().BeEquivalentTo("clip.HEIC", "clip.mov");
    }

    [Fact]
    public async Task RunAsync_HeicWithoutMovSibling_EnqueuesSingleFileItemAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.HEIC", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle()
            .Which.Item.Should().BeOfType<SingleFileItem>();
    }

    [Fact]
    public async Task RunAsync_PairedMovFile_IsNotEnqueuedAsSeparateSingleFileItemAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.MOV", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle();
    }

    [Fact]
    public async Task RunAsync_MovWithoutHeicSibling_EnqueuesSingleFileItemAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/video.MOV", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle()
            .Which.Item.Should().BeOfType<SingleFileItem>()
            .Which.MediaType.Should().Be(MediaType.Video);
    }

    // ==========================================================================
    // Unsupported file types
    // ==========================================================================

    [Fact]
    public async Task RunAsync_UnsupportedFileExtension_IsSkippedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/document.pdf", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_MixedSupportedAndUnsupported_OnlySupportedFilesAreProcessedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/document.pdf", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle()
            .Which.Item.Should().BeOfType<SingleFileItem>()
            .Which.AbsolutePath.Should().Be("/data/originals/mira/photo.jpg");
    }

    [Fact]
    public async Task RunAsync_UnsupportedFile_IsCountedAndLoggedAtDebugUnlikeExcludedOnesAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.AAE", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/notes.txt", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/._IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/@eaDir/notes.txt", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        result.Result.SkippedUnsupported.Should().Be(2);
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Message.Contains("IMG_0001.AAE"))
            .Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Debug
                && e.Message == "Skipping unsupported file type: /data/originals/mira/IMG_0001.AAE.");
    }

    // ==========================================================================
    // Relative paths
    // ==========================================================================

    [Fact]
    public async Task RunAsync_SingleFileItem_RelativePathIsRelativeToRootPathAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/2024/summer/beach.jpg", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        var item = fixture.ProcessedContexts.Single().Item.Should()
            .BeOfType<SingleFileItem>().Subject;
        item.RelativePath.Should().Be("2024/summer/beach.jpg");
    }

    // ==========================================================================
    // Cross-directory isolation
    // ==========================================================================

    [Fact]
    public async Task RunAsync_SameBaseNameInDifferentDirectories_NotPairedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b/IMG_0001.MOV", new MockFileData([]));

        var pipeline = fixture.Build();
        await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().HaveCount(2);
        fixture.ProcessedContexts.Should().AllSatisfy(context =>
            context.Item.Should().BeOfType<SingleFileItem>());
    }

    // ==========================================================================
    // Empty directory
    // ==========================================================================

    [Fact]
    public async Task RunAsync_SingleConsumer_StillIngestsEveryFileAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData("a"));
        fixture.FileSystem.AddFile("/data/originals/mira/sub/b.jpg", new MockFileData("b"));

        await fixture.Build(maxConcurrentFiles: 1).RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Select(c => c.Item.RelativePath)
            .Should().BeEquivalentTo("a.jpg", Path.Combine("sub", "b.jpg"));
    }

    [Fact]
    public async Task RunAsync_EmptyDirectory_CompletesWithoutExceptionAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddDirectory("/data/originals/mira");

        var pipeline = fixture.Build();
        var act = async () => await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        await act.Should().NotThrowAsync();
        fixture.ProcessedContexts.Should().BeEmpty();
    }

    // ==========================================================================
    // Shutdown
    // ==========================================================================

    [Fact]
    public async Task RunAsync_CancellationRequestedWhileIngesting_StopsWithoutTakingTheNextFileAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.jpg", new MockFileData([]));
        using var cts = new CancellationTokenSource();
        var seen = new List<IngestionContext>();

        var pipeline = fixture.BuildWithMiddlewares([new CancellingMiddleware(cts, seen)], maxConcurrentFiles: 1);
        var act = async () => await pipeline.RunAsync(MakeConfig("/data/originals/mira"), NoProgress, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        seen.Should().HaveCount(1);
    }

    [Fact]
    public async Task RunAsync_ItemFails_StillIngestsTheRemainingFilesAndTriesItAgainAfterTheWalkAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        var seen = new List<IngestionContext>();

        var run = await fixture.BuildWithMiddlewares([new FailingOnFirstItemMiddleware(seen)], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig("/data/originals/mira"), NoProgress, CancellationToken.None);

        seen.Select(c => c.Item.RelativePath).Should().Equal("a.jpg", "b.jpg", "a.jpg");
        run.Result.Should().Be(new CrawlResult(Found: 2, Processed: 2, Failed: 0));
        run.Failures.Should().BeEmpty();
        run.SucceededPaths.Should().BeEquivalentTo("a.jpg", "b.jpg");
    }

    [Fact]
    public async Task RunAsync_ItemFailsOnTheRetryToo_CountsAsFailedWithItsReasonAndTheFingerprintTheWalkReadAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([1]) { LastWriteTime = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) });
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        var attempts = new List<string>();

        var run = await fixture.BuildWithMiddlewares([new GrowingAndFailingMiddleware(fixture.FileSystem, "a.jpg", attempts)], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig("/data/originals/mira"), FileIngestionPipelines.NoFailures(), NoProgress, CancellationToken.None);

        attempts.Should().Equal("a.jpg", "b.jpg", "a.jpg");
        run.Result.Should().Be(new CrawlResult(Found: 2, Processed: 1, Failed: 1));
        run.Failures.Should().Equal(new FailedItem("a.jpg", $"1:{new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).Ticks}", "IOException: locked"));
        run.SucceededPaths.Should().BeEquivalentTo("b.jpg");
        fixture.Logger.Collector.GetSnapshot().Select(e => (e.Level, e.Message)).Should().Equal(
            (LogLevel.Debug, "Failed to ingest /data/originals/mira/a.jpg, trying again after the walk: locked"),
            (LogLevel.Error, "Failed to ingest /data/originals/mira/a.jpg."));
    }

    [Fact]
    public async Task RunAsync_BrokenFile_IsNotTriedAgainWithinTheCrawlAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]) { LastWriteTime = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) });
        var attempts = 0;
        var middleware = Substitute.For<IIngestionMiddleware>();
        middleware.CanInvoke(Arg.Any<IngestionContext>()).Returns(true);
        middleware.InvokeAsync(Arg.Any<IngestionContext>(), Arg.Any<IngestionDelegate>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                attempts++;
                return Task.FromException(new IncompleteImageException("The image data is incomplete."));
            });

        var run = await fixture.BuildWithMiddlewares([middleware])
            .RunAsync(MakeConfig(), FileIngestionPipelines.NoFailures(), NoProgress, CancellationToken.None);

        attempts.Should().Be(1);
        run.Failures.Should().Equal(new FailedItem(
            "a.jpg", $"0:{new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).Ticks}", "IncompleteImageException: The image data is incomplete."));
    }

    private static Exception BrokenFileFailure(string decoder) => decoder switch
    {
        "completeness check" => new IncompleteImageException("The image data is incomplete."),
        "Magick.NET" => new UnreadableImageException("InsufficientImageDataInFile `' @ error/png.c/ReadPNGImage/3967"),
        "MetadataExtractor" => new MetadataExtractor.ImageProcessingException("File format could not be determined."),
        "FFmpeg" => new FfmpegException("Invalid data found when processing input."),
        _ => throw new ArgumentOutOfRangeException(nameof(decoder), decoder, null),
    };

    [Theory]
    [InlineData("completeness check")]
    [InlineData("Magick.NET")]
    [InlineData("MetadataExtractor")]
    [InlineData("FFmpeg")]
    public async Task RunAsync_FileWhoseBytesAreBroken_LogsOneWarningWithItsReasonAndNoStackTraceAsync(string decoder)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        var failure = BrokenFileFailure(decoder);

        var run = await fixture.BuildWithMiddlewares([new ThrowingMiddleware(failure)])
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        run.Result.Failed.Should().Be(1);
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Warning
                && e.Message == $"Failed to ingest /data/originals/mira/a.jpg: {failure.Message}"
                && e.Exception == null);
    }

    [Fact]
    public async Task RunAsync_UnexpectedFailure_LogsAnErrorWithTheExceptionAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        var failure = new InvalidOperationException("boom");

        var run = await fixture.BuildWithMiddlewares([new ThrowingMiddleware(failure)])
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        run.Result.Failed.Should().Be(1);
        fixture.Logger.Collector.GetSnapshot().Should().Satisfy(
            e => e.Level == LogLevel.Debug && e.Message == "Failed to ingest /data/originals/mira/a.jpg, trying again after the walk: boom"
                && e.Exception == null,
            e => e.Level == LogLevel.Error && e.Message == "Failed to ingest /data/originals/mira/a.jpg." && e.Exception == failure);
    }

    // ==========================================================================
    // Waiting for space
    // ==========================================================================

    [Fact]
    public async Task RunAsync_FileThatWaitsForSpace_IsNeitherProcessedNorFailedNorTriedAgainAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        var attempts = new List<string>();
        var progress = Substitute.For<IWorkProgress>();

        var run = await fixture.BuildWithMiddlewares([new ScriptedMiddleware(context =>
            {
                attempts.Add(context.Item.RelativePath);
                return context.Item.RelativePath == "a.jpg" ? throw new WaitingForSpaceException() : Task.CompletedTask;
            })], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), progress, CancellationToken.None);

        attempts.Should().Equal("a.jpg", "b.jpg");
        run.Result.Should().Be(new CrawlResult(Found: 2, Processed: 1, Failed: 0) { WaitingForSpace = 1 });
        run.Failures.Should().BeEmpty();
        run.SucceededPaths.Should().Equal("b.jpg");
        run.FoundPaths.Should().BeEquivalentTo("a.jpg", "b.jpg");
        run.ReachedPaths.Should().BeEquivalentTo("a.jpg", "b.jpg");
        progress.Received().Report(2, 2);
        fixture.Logger.Collector.GetSnapshot().Should().NotContain(e => e.Level > LogLevel.Debug);
    }

    [Fact]
    public async Task RunAsync_FileThatWaitedForSpace_IsReadByTheNextCrawlOnceThereIsSpaceAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        var full = true;
        var pipeline = fixture.BuildWithMiddlewares([new ScriptedMiddleware(_ =>
            full ? throw new WaitingForSpaceException() : Task.CompletedTask)]);
        var first = await pipeline.RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        full = false;
        var next = await pipeline.RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        first.Result.Should().Be(new CrawlResult(Found: 1, Processed: 0, Failed: 0) { WaitingForSpace = 1 });
        next.Result.Should().Be(new CrawlResult(Found: 1, Processed: 1, Failed: 0));
        next.SucceededPaths.Should().Equal("a.jpg");
    }

    [Fact]
    public async Task RunAsync_WriteThatRanOutOfSpace_WaitsAndMakesEveryLaterFileWaitAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddDrive("/", new MockDriveData { AvailableFreeSpace = long.MaxValue });
        fixture.FileSystem.AddFile("/data/originals/mira/a.mov", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.jpg", new MockFileData([]));
        var attempts = new List<string>();

        var run = await fixture.BuildWithMiddlewares([new ScriptedMiddleware(context =>
            {
                attempts.Add(context.Item.RelativePath);
                if (context.Item.RelativePath == "c.jpg")
                    return Task.CompletedTask;
                context.Space.Admit(context.AttemptId, ProxyPart.Primary, 0);
                return context.Item.RelativePath == "a.mov"
                    ? throw new FfmpegException("ffmpeg", "-i a.mov", 228, "No space left on device")
                    : Task.CompletedTask;
            })], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        attempts.Should().Equal("a.mov", "b.jpg", "c.jpg");
        run.Result.Should().Be(new CrawlResult(Found: 3, Processed: 1, Failed: 0) { WaitingForSpace = 2 });
        run.SucceededPaths.Should().Equal("c.jpg");
        fixture.Logger.Collector.GetSnapshot().Should().NotContain(e => e.Level > LogLevel.Debug);
    }

    [Fact]
    public async Task RunAsync_NoSpaceOnTheRetryPass_WaitsInsteadOfFailingAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        var attempts = 0;

        var run = await fixture.BuildWithMiddlewares([new ScriptedMiddleware(_ =>
                ++attempts == 1 ? throw new InvalidOperationException("locked") : throw new IOException("write failed", 122))])
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        attempts.Should().Be(2);
        run.Result.Should().Be(new CrawlResult(Found: 1, Processed: 0, Failed: 0) { WaitingForSpace = 1 });
        run.Failures.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_FinishedFile_ReleasesTheSpaceItHeldAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddDrive("/", new MockDriveData { AvailableFreeSpace = 6_000_000_001 });
        fixture.FileSystem.AddFile("/data/originals/mira/a.mov", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.mov", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.mov", new MockFileData([]));

        var run = await fixture.BuildWithMiddlewares([new ScriptedMiddleware(context =>
            {
                context.Space.Admit(context.AttemptId, ProxyPart.Primary, 1_000_000_000);
                return context.Item.RelativePath == "b.mov" ? throw new IncompleteImageException("cut") : Task.CompletedTask;
            })], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        run.Result.Should().Be(new CrawlResult(Found: 3, Processed: 2, Failed: 1));
    }

    // ==========================================================================
    // Files that keep failing
    // ==========================================================================

    private static readonly DateTime Written = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private static IngestionFailure FailureRow(string path, string fingerprint) => new()
    {
        FilePath = path,
        Fingerprint = fingerprint,
        Failures = 3,
        Reason = "IOException: locked",
        FirstFailedAt = Instant.FromUtc(2026, 11, 1, 0, 0),
        LastFailedAt = Instant.FromUtc(2026, 11, 2, 0, 0),
        RetryAfter = Instant.FromUtc(2026, 11, 3, 0, 0),
    };

    [Fact]
    public async Task RunAsync_FailingLivePhotoNotDueAndUnchanged_IsSkippedLoggedAndKeptFoundButNotCountedInFoundAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/live.heic", new MockFileData([1, 2]) { LastWriteTime = Written });
        fixture.FileSystem.AddFile("/data/originals/mira/live.mov", new MockFileData([1, 2, 3]) { LastWriteTime = Written });
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Instant.FromUtc(2026, 11, 2, 12, 0));
        var failing = new FailingFiles(
            new Dictionary<string, IngestionFailure> { ["live.heic"] = FailureRow("live.heic", $"2:{Written.Ticks}|3:{Written.Ticks}") },
            clock);
        var progress = new RecordingProgress();

        var run = await fixture.Build(maxConcurrentFiles: 1).RunAsync(MakeConfig(), failing, progress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("b.jpg");
        run.Result.Should().Be(new CrawlResult(Found: 1, Processed: 1, Failed: 0) { SkippedFailing = 1 });
        run.FoundPaths.Should().BeEquivalentTo("live.heic", "live.mov", "b.jpg");
        run.ReachedPaths.Should().BeEquivalentTo("live.heic", "b.jpg");
        run.SucceededPaths.Should().BeEquivalentTo("b.jpg");
        progress.Reports[^1].Should().Be(new WorkProgress(1, 1));
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Warning)
            .Which.Message.Should().Be(
                "Skipping /data/originals/mira/live.heic: it failed on 3 crawls in a row since 2026-11-01T00:00:00Z, last with IOException: locked. "
                + "It is tried again from 2026-11-03T00:00:00Z, or as soon as it changes.");
    }

    // ==========================================================================
    // Counts and progress
    // ==========================================================================

    [Fact]
    public async Task RunAsync_CountsItemsFoundProcessedAndFailed_ALivePhotoPairAsOneAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.MOV", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/notes.txt", new MockFileData([]));

        var progress = new RecordingProgress();

        var run = await fixture.BuildWithMiddlewares([new FailingOnPathMiddleware("a.jpg")], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), progress, CancellationToken.None);

        run.Result.Should().Be(new CrawlResult(Found: 3, Processed: 2, Failed: 1) { SkippedUnsupported = 1 });
        progress.Reports[^1].Should().Be(new WorkProgress(3, 3));
    }

    [Fact]
    public async Task RunAsync_CountsTheDuplicateCopiesOfItemsThatSucceededOnlyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/d.jpg", new MockFileData([]));
        var middleware = new ScriptedClassificationMiddleware(
            new ScriptedItem(FileOutcome.DuplicateCopy),
            new ScriptedItem(FileOutcome.DuplicateCopy, FileOutcome.DuplicateCopy),
            new ScriptedItem(FileOutcome.DuplicateCopy, Fails: true),
            new ScriptedItem(FileOutcome.Unchanged));

        var result = await fixture.BuildWithMiddlewares([middleware], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        (result.Result, result.DuplicateCopies).Should().Be((new CrawlResult(Found: 4, Processed: 3, Failed: 1), 3));
    }

    [Fact]
    public async Task RunAsync_CountsIngestedItemsAndUnsupportedFiles_ALivePhotoPairAsOneAndExcludedFilesNotAtAllAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.HEIC", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.MOV", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/d.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/e.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/f.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/g.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0002.AAE", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/notes.txt", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/._a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/@eaDir/notes.txt", new MockFileData([]));
        var middleware = new ScriptedClassificationMiddleware(
            new ScriptedItem(FileOutcome.New, FileOutcome.New),
            new ScriptedItem(FileOutcome.New),
            new ScriptedItem(FileOutcome.ContentChanged),
            new ScriptedItem(FileOutcome.AutoRestoredContentChanged),
            new ScriptedItem(FileOutcome.Unchanged),
            new ScriptedItem(FileOutcome.Moved),
            new ScriptedItem(FileOutcome.DuplicateCopy),
            new ScriptedItem(FileOutcome.New, Fails: true));

        var result = await fixture.BuildWithMiddlewares([middleware], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        result.Result.Should().Be(new CrawlResult(Found: 8, Processed: 7, Failed: 1) { Ingested = 4, SkippedUnsupported = 2 });
    }

    [Fact]
    public async Task RunAsync_CountsTheSoftDeletesAndAutoRestoresOfItemsThatSucceededOnlyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/c.jpg", new MockFileData([]));
        var middleware = new ScriptedClassificationMiddleware(
            new ScriptedItem(FileOutcome.OverwrittenByMove, SoftDeleted: 1, AutoRestored: 1),
            new ScriptedItem(FileOutcome.AutoRestored, Fails: true, AutoRestored: 1),
            new ScriptedItem(FileOutcome.OverwrittenByCopy, SoftDeleted: 1));

        var result = await fixture.BuildWithMiddlewares([middleware], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        (result.SoftDeleted, result.AutoRestored).Should().Be((2, 1));
    }

    // ==========================================================================
    // Links
    // ==========================================================================

    [Fact]
    public async Task RunAsync_LinkToAMediaFile_IsSkippedCountedAndLoggedByItsPathUnderTheRootAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/other/IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/real.jpg", new MockFileData([]));
        fixture.FileSystem.File.CreateSymbolicLink("/data/originals/mira/2024/linked.jpg", "/other/IMG_0001.jpg");

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("2024/real.jpg");
        result.Result.Should().Be(new CrawlResult(Found: 1, Processed: 1, Failed: 0) { SkippedLinks = 1 });
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Message.StartsWith("Skipping link", StringComparison.Ordinal))
            .Which.Should().Match<FakeLogRecord>(e => e.Level == LogLevel.Warning
                && e.Message == "Skipping link 2024/linked.jpg: a crawl never follows links.");
    }

    [Fact]
    public async Task RunAsync_FileRefusedAtListing_IsCountedAsALinkWarnedAsRefusedAndNotFoundAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/2024/real.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/swapped.jpg", new MockFileData([]));
        fixture.Originals.Refuse("/data/originals/mira/2024/swapped.jpg");

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("2024/real.jpg");
        result.Result.Should().Be(new CrawlResult(Found: 1, Processed: 1, Failed: 0) { SkippedLinks = 1 });
        result.FoundPaths.Should().BeEquivalentTo("2024/real.jpg");
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Level == LogLevel.Warning)
            .Which.Message.Should().Be("Skipping 2024/swapped.jpg: it is a link, sits behind one, or is not a regular file.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_FileThatCannotBeOpenedAtListing_IsFoundFailedAndKeptWithAnUnreadFingerprintAsync(bool gone)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/locked.jpg", new MockFileData([1]));
        Exception error = gone ? new FileNotFoundException("gone") : new UnauthorizedAccessException("denied");
        fixture.Originals.Throw("/data/originals/mira/locked.jpg", error);

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().BeEmpty();
        result.Result.Should().Be(new CrawlResult(Found: 1, Processed: 0, Failed: 1));
        result.FoundPaths.Should().BeEquivalentTo("locked.jpg");
        result.Failures.Should().Equal(new FailedItem("locked.jpg", "-", $"{error.GetType().Name}: {error.Message}"));
    }

    [Fact]
    public async Task RunAsync_FileThatThrowsSomethingElseAtListing_StopsTheCrawlAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/odd.jpg", new MockFileData([1]));
        fixture.Originals.Throw("/data/originals/mira/odd.jpg", new InvalidOperationException("odd"));

        var act = () => fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("odd");
    }

    [Fact]
    public async Task RunAsync_FileRefusedAfterTheWalkFoundIt_FailsAfterItsRetryWithoutAnyReadAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/swapped.jpg", new MockFileData([1]) { LastWriteTime = Written });
        fixture.Originals.Refuse("/data/originals/mira/swapped.jpg", fromOpen: 2);

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().BeEmpty();
        result.Result.Should().Be(new CrawlResult(Found: 1, Processed: 0, Failed: 1));
        result.FoundPaths.Should().BeEquivalentTo("swapped.jpg");
        result.Failures.Should().Equal(new FailedItem(
            "swapped.jpg",
            $"1:{Written.Ticks}",
            "RefusedOriginalException: swapped.jpg is not the file at its path under the storage root."));
        fixture.Originals.OpensOf("/data/originals/mira/swapped.jpg").Should().Be(3);
    }

    [Fact]
    public async Task RunAsync_LivePhotoVideoRefusedAfterTheWalkFoundIt_FailsThePairAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/live.heic", new MockFileData([1]));
        fixture.FileSystem.AddFile("/data/originals/mira/live.mov", new MockFileData([1]));
        fixture.Originals.Refuse("/data/originals/mira/live.mov", fromOpen: 2);

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().BeEmpty();
        result.Failures.Should().ContainSingle().Which.Reason.Should().StartWith("RefusedOriginalException: live.mov ");
        fixture.Originals.HeldCount.Should().Be(0);
    }

    [Theory]
    [InlineData("live.heic", "live.mov", MediaType.Video)]
    [InlineData("live.mov", "live.heic", MediaType.Image)]
    public async Task RunAsync_LivePhotoHalfRefusedAtListing_TheOtherHalfIngestsAloneAsync(string refused, string alone, MediaType type)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/live.heic", new MockFileData([1]));
        fixture.FileSystem.AddFile("/data/originals/mira/live.mov", new MockFileData([1]));
        fixture.Originals.Refuse($"/data/originals/mira/{refused}");

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        fixture.ProcessedContexts.Should().ContainSingle().Which.Item.Should().Be(
            new SingleFileItem($"/data/originals/mira/{alone}", alone, type));
        result.Result.SkippedLinks.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_LivePhoto_HoldsBothHalvesForTheItemAndClosesThemAfterAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/live.heic", new MockFileData([1]));
        fixture.FileSystem.AddFile("/data/originals/mira/live.mov", new MockFileData([2, 2]));
        var held = new List<(long Photo, long Video, int Count)>();
        var middleware = Substitute.For<IIngestionMiddleware>();
        middleware.CanInvoke(Arg.Any<IngestionContext>()).Returns(true);
        middleware.InvokeAsync(Arg.Any<IngestionContext>(), Arg.Any<IngestionDelegate>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var context = call.Arg<IngestionContext>();
                held.Add((context.Original.Length, context.Secondary!.Original.Length, fixture.Originals.HeldCount));
                return Task.CompletedTask;
            });

        await fixture.BuildWithMiddlewares([middleware]).RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        held.Should().Equal((1L, 2L, 2));
        fixture.Originals.HeldCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_FileOfNoMediaType_IsNeverOpenedAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/notes.txt", new MockFileData([1]));

        await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        fixture.Originals.OpensOf("/data/originals/mira/notes.txt").Should().Be(0);
    }

    [Theory]
    [InlineData("/data/originals/mira")]
    [InlineData("/data/originals")]
    public async Task RunAsync_RootReachedThroughALink_FailsTheCrawlBeforeTheWalkAsync(string link)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile($"/elsewhere/{link.Length}/mira/a.jpg", new MockFileData([1]));
        fixture.FileSystem.AddDirectory("/data");
        if (link == "/data/originals")
            fixture.FileSystem.Directory.CreateSymbolicLink(link, $"/elsewhere/{link.Length}");
        else
            fixture.FileSystem.Directory.CreateSymbolicLink(link, $"/elsewhere/{link.Length}/mira");

        var act = () => fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        await act.Should().ThrowAsync<IOException>().WithMessage(
            $"The storage root /data/originals/mira is reached through the link {link}: a crawl never follows links.");
        fixture.ProcessedContexts.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_LinkToAFolderInsideTheRoot_IsSkippedWhileTheRealFolderIsCrawledOnceAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/2024/a.jpg", new MockFileData([]));
        fixture.FileSystem.Directory.CreateSymbolicLink("/data/originals/mira/again", "/data/originals/mira/2024");

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        ProcessedRelativePaths(fixture).Should().Equal("2024/a.jpg");
        result.Result.SkippedLinks.Should().Be(1);
        result.WalkComplete.Should().BeTrue();
        fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(e => e.Message == "Skipping link again: a crawl never follows links.");
    }

    private static string WithoutLinks(string path)
    {
        var real = "/";
        foreach (var name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, name);
            if (new DirectoryInfo(real).ResolveLinkTarget(returnFinalTarget: true) is { } target)
                real = target.FullName;
        }

        return real;
    }

    [Fact]
    public async Task RunAsync_RealLinksOnDisk_NothingBehindThemIsIngestedAsync()
    {
        var temp = Directory.CreateTempSubdirectory("anichron-links-");
        try
        {
            var real = WithoutLinks(temp.FullName);
            var root = Path.Combine(real, "mira");
            var outside = Path.Combine(real, "alice");
            Directory.CreateDirectory(Path.Combine(outside, "2024"));
            Directory.CreateDirectory(root);
            await File.WriteAllBytesAsync(Path.Combine(outside, "a.jpg"), [], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(outside, "2024", "b.jpg"), [], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(root, "real.jpg"), [], TestContext.Current.CancellationToken);
            Directory.CreateSymbolicLink(Path.Combine(root, "alice"), outside);
            File.CreateSymbolicLink(Path.Combine(root, "a.jpg"), Path.Combine(outside, "a.jpg"));
            var fixture = new TestFixture { RealFileSystem = new FileSystem() };

            var result = await fixture.Build().RunAsync(MakeConfig(root), NoProgress, CancellationToken.None);

            ProcessedRelativePaths(fixture).Should().Equal("real.jpg");
            result.Result.Should().Be(new CrawlResult(Found: 1, Processed: 1, Failed: 0) { SkippedLinks = 2 });
            result.WalkComplete.Should().BeTrue();
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    // ==========================================================================
    // What the walk found
    // ==========================================================================

    [Fact]
    public async Task RunAsync_FoundPaths_HoldEveryQueuedFileIncludingBothLivePhotoHalvesAndFailedItemsAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/2024/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/live.heic", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/2024/live.mov", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/b.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/notes.txt", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/@eaDir/a.jpg", new MockFileData([]));
        var middleware = new ScriptedClassificationMiddleware(
            new ScriptedItem(FileOutcome.Unchanged, Fails: true),
            new ScriptedItem(FileOutcome.Unchanged),
            new ScriptedItem(FileOutcome.Unchanged));

        var result = await fixture.BuildWithMiddlewares([middleware], maxConcurrentFiles: 1)
            .RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        result.FoundPaths.Should().BeEquivalentTo("2024/a.jpg", "2024/live.heic", "2024/live.mov", "b.jpg");
        result.WalkComplete.Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_FoundPaths_CompareByExactSpellingAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.JPG", new MockFileData([]));

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        result.FoundPaths.Should().Contain("IMG_0001.JPG").And.NotContain("img_0001.jpg");
    }

    [Fact]
    public async Task RunAsync_UnreadableSubfolder_LeavesTheWalkIncompleteAsync()
    {
        var fixture = new TestFixture { UnreadableDirectory = "/data/originals/mira/locked" };
        fixture.FileSystem.AddFile("/data/originals/mira/IMG_0001.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/locked/IMG_0002.jpg", new MockFileData([]));

        var result = await fixture.Build().RunAsync(MakeConfig(), NoProgress, CancellationToken.None);

        result.WalkComplete.Should().BeFalse();
        result.FoundPaths.Should().BeEquivalentTo("IMG_0001.jpg");
    }

    [Fact]
    public async Task RunAsync_ReportsProgressWithoutATotalUntilTheWalkEndsAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/sub/b.jpg", new MockFileData([]));
        var progress = new RecordingProgress();

        await fixture.Build(maxConcurrentFiles: 1).RunAsync(MakeConfig(), progress, CancellationToken.None);

        progress.Reports[0].Should().Be(new WorkProgress(0, null));
        progress.Reports[^1].Should().Be(new WorkProgress(2, 2));
        progress.Reports.Should().OnlyContain(report => report.Done <= 2);
    }

    [Fact]
    public async Task RunAsync_SecondRunOverTheSameFolder_ConvergesOnTheSameCountsAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/a.jpg", new MockFileData([]));
        fixture.FileSystem.AddFile("/data/originals/mira/sub/b.jpg", new MockFileData([]));
        var pipeline = fixture.Build();
        var config = MakeConfig();

        var first = await pipeline.RunAsync(config, NoProgress, CancellationToken.None);
        var second = await pipeline.RunAsync(config, NoProgress, CancellationToken.None);

        (first.Result, first.DuplicateCopies, second.Result, second.DuplicateCopies)
            .Should().Be((new CrawlResult(2, 2, 0), 0, new CrawlResult(2, 2, 0), 0));
        second.FoundPaths.Should().BeEquivalentTo(first.FoundPaths);
    }

    private sealed class RecordingProgress : IWorkProgress
    {
        public List<WorkProgress> Reports { get; } = [];

        public void Report(long done, long? total = null)
        {
            lock (Reports)
                Reports.Add(new WorkProgress(done, total));
        }
    }

    // ==========================================================================
    // Producer exception
    // ==========================================================================

    [Fact]
    public async Task RunAsync_RootDirectoryDoesNotExist_ThrowsDirectoryNotFoundExceptionAsync()
    {
        var fixture = new TestFixture();

        var pipeline = fixture.Build();
        var act = async () => await pipeline.RunAsync(MakeConfig("/nonexistent"), NoProgress, CancellationToken.None);

        await act.Should().ThrowAsync<DirectoryNotFoundException>();
    }

    // ==========================================================================
    // Helpers
    // ==========================================================================

    private sealed class CancellingMiddleware(CancellationTokenSource cts, List<IngestionContext> seen)
        : IIngestionMiddleware
    {
        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public async Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
        {
            _ = next;
            seen.Add(context);
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        }
    }

    private sealed class ScriptedMiddleware(Func<IngestionContext, Task> invoke) : IIngestionMiddleware
    {
        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct) => invoke(context);
    }

    private sealed class ThrowingMiddleware(Exception failure) : IIngestionMiddleware
    {
        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
            => Task.FromException(failure);
    }

    private sealed class FailingOnPathMiddleware(string relativePath) : IIngestionMiddleware
    {
        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
            => context.Item.RelativePath == relativePath
                ? Task.FromException(new InvalidOperationException("boom"))
                : Task.CompletedTask;
    }

    private sealed class GrowingAndFailingMiddleware(MockFileSystem fileSystem, string relativePath, List<string> attempts)
        : IIngestionMiddleware
    {
        public static DateTime GrownAt { get; } = new(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc);

        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
        {
            attempts.Add(context.Item.RelativePath);
            if (context.Item.RelativePath != relativePath)
                return Task.CompletedTask;

            var length = fileSystem.FileInfo.New(context.Item.AbsolutePath).Length;
            fileSystem.AddFile(context.Item.AbsolutePath, new MockFileData(new byte[length < 10 ? 10 : 20]) { LastWriteTime = GrownAt });
            return Task.FromException(new IOException("locked"));
        }
    }

    private sealed class FailingOnFirstItemMiddleware(List<IngestionContext> seen) : IIngestionMiddleware
    {
        public int Order => 10;
        public bool CanInvoke(IngestionContext context) => true;

        public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
        {
            _ = (next, ct);
            seen.Add(context);
            if (seen.Count == 1)
                throw new InvalidOperationException("boom");

            return Task.CompletedTask;
        }
    }
}
