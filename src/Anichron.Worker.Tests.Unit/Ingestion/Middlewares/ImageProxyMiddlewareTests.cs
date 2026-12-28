using Anichron.Core;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.TestDoubles;
using ImageMagick;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class ImageProxyMiddlewareTests
{
    private sealed class TestFixture
    {
        internal static readonly byte[] MinimalPng = CreateMinimalPng();

        private static byte[] CreateMinimalPng()
        {
            using var image = new MagickImage(MagickColors.Black, 1, 1);
            return image.ToByteArray(MagickFormat.Png);
        }

        public IImageProcessor ImageProcessor { get; } = Substitute.For<IImageProcessor>();
        public MockFileSystem FileSystem { get; } = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/data/originals/mira/photo.jpg"] = new MockFileData(MinimalPng),
        });
        public Instant Now { get; } = Instant.FromUtc(2026, 5, 19, 10, 0, 0);

        public TestFixture()
        {
            var clock = Substitute.For<IClock>();
            clock.GetCurrentInstant().Returns(Now);
            Clock = clock;

            ImageProcessor.EncodeThumbnailAsync(Arg.Any<UprightImage>(), Arg.Any<CancellationToken>())
                .Returns([0x01, 0x02]);
            ImageProcessor.EncodeFullPreviewAsync(Arg.Any<UprightImage>(), Arg.Any<CancellationToken>())
                .Returns([0x03, 0x04]);
            ImageProcessor.ComputeBlurhashAsync(Arg.Any<UprightImage>(), Arg.Any<CancellationToken>())
                .Returns("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");

            DirectoryStrategy.GetDirectory(Arg.Any<Guid>(), Arg.Any<string>()).Returns("ab/cd");
        }

        public IClock Clock { get; }
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        public IProxyDirectoryStrategy DirectoryStrategy { get; } = Substitute.For<IProxyDirectoryStrategy>();
        public IVideoFrameExtractor FrameExtractor { get; } = Substitute.For<IVideoFrameExtractor>();
        public RecordingDecoder Decoder { get; } = new();

        public ImageProxyMiddleware Build(IImageProcessor? imageProcessor = null, WorkerSettings? settings = null)
        {
            imageProcessor ??= ImageProcessor;
            var options = Options.Create(settings ?? new WorkerSettings());
            return Build(
                [new ThumbnailGenerator(imageProcessor, options), new FullPreviewGenerator(imageProcessor, options)],
                new BlurhashEncoder(imageProcessor, options));
        }

        public ImageProxyMiddleware Build(IEnumerable<IImageProxyGenerator> generators, BlurhashEncoder? blurhashEncoder = null)
        {
            return new(generators,
                       blurhashEncoder ?? new BlurhashEncoder(ImageProcessor, Options.Create(new WorkerSettings())),
                       new UprightImageSource(Decoder, FrameExtractor),
                       DirectoryStrategy,
                       new ProxyStagingWriter(
                           FileSystem,
                           Clock,
                           GuidFactory,
                           Substitute.For<ILogger<ProxyStagingWriter>>()),
                       FileSystem,
                       Substitute.For<ILogger<ImageProxyMiddleware>>());
        }
    }

    private sealed class RecordingDecoder : IUprightImageDecoder
    {
        public List<IReadOnlyCollection<ProxyBound>> Bounds { get; } = [];

        public Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
        {
            Bounds.Add([.. bounds]);
            return PictureMemories.Decoder().DecodeAsync(original, bounds, ct);
        }
    }

    private static IngestionContext MakeContext(MockFileSystem files, IngestionItem? item = null)
        => IngestionContexts.Of(
            item ?? new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
            files: files,
            config: new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
            assetId: Guid.NewGuid(),
            contentHash: "0123456789abcdef",
            secondaryHash: "fedcba9876543210");

    private static Task NoOpNextAsync(IngestionContext ctx, CancellationToken ct)
    {
        _ = (ctx, ct);
        return Task.CompletedTask;
    }

    // ==========================================================================
    // InvokeAsync
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_Always_CallsNextAsync()
    {
        var fixture = new TestFixture();
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        await fixture.Build().InvokeAsync(MakeContext(fixture.FileSystem), NextAsync, CancellationToken.None);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsTwoProxyFilesToContextAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().HaveCount(2);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsThumbnailProxyAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().ContainSingle(p => p.ProxyType == ProxyType.Thumbnail);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsFullPreviewProxyAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().ContainSingle(p => p.ProxyType == ProxyType.FullPreview);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_PutsTheBlurhashOnTheContextAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.Blurhash.Should().Be("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyPathsStartWithStrategyDirectoryAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.ProxyPath.Should().StartWith("ab/cd"));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyFilesHaveContextAssetIdAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.AssetId.Should().Be(context.AssetId));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyFilesHaveCreatedAtFromClockAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.CreatedAt.Should().Be(fixture.Now));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesThumbnailFileToDiskAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg").Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesPreviewFileToDiskAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.FileExists("/data/proxies/ab/cd/preview.jpg").Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesOnlyTheThumbnailAndPreviewFilesAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.AllFiles.Where(path => path.StartsWith("/data/proxies/", StringComparison.Ordinal))
            .Should().BeEquivalentTo("/data/proxies/ab/cd/thumbnail.jpg", "/data/proxies/ab/cd/preview.jpg");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_DerivesDirectoryFromConfigIdAndContentHashAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        // Not the asset id, and not the Live Photo secondary hash ("fedcba9876543210").
        fixture.DirectoryStrategy.Received(1).GetDirectory(context.Config.Id, "0123456789abcdef");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_LeavesNoTemporaryFilesOnDiskAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.AllFiles.Should().NotContain(path => path.EndsWith(".tmp"));
    }

    [Fact]
    public async Task InvokeAsync_UnreadableOriginal_FailsWithoutProxiesOrNextAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData([0x00, 0x01, 0x02, 0x03]));
        var context = MakeContext(fixture.FileSystem);
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        var act = () => fixture.Build().InvokeAsync(context, NextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<UnreadableImageException>();
        context.ProxyFiles().Should().BeEmpty();
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task InvokeAsync_GeneratorThrows_DropsTemporaryFileAsync()
    {
        var fixture = new TestFixture();
        fixture.ImageProcessor.EncodeThumbnailAsync(Arg.Any<UprightImage>(), Arg.Any<CancellationToken>())
            .Returns<byte[]>(_ => throw new InvalidOperationException("boom"));

        var act = () => fixture.Build().InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        fixture.FileSystem.AllFiles.Should().NotContain(path => path.EndsWith(".tmp"));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_NeverExtractsAVideoFrameAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        await fixture.FrameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    // ==========================================================================
    // Standalone video: the poster
    // ==========================================================================

    private static IngestionContext MakeVideoContext(MockFileSystem files)
        => MakeContext(files, new SingleFileItem("/data/originals/mira/clip.mov", "clip.mov", MediaType.Video));

    private static async Task<(IngestionContext Context, TestFixture Fixture)> IngestVideoFrameAsync(int width, int height)
    {
        var fixture = new TestFixture();
        fixture.FrameExtractor.ExtractAsync(new VideoInput("/proc/held/data/originals/mira/clip.mov", "mov"), Arg.Any<CancellationToken>())
            .Returns(_ => TestImages.Blank(width, height));
        var settings = new WorkerSettings();
        var context = MakeVideoContext(fixture.FileSystem);

        await fixture.Build(new MagickImageProcessor(Options.Create(settings)), settings)
            .InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        return (context, fixture);
    }

    private static async Task<PixelSize> SizeOfAsync(TestFixture fixture, string proxyFileName)
    {
        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return SizeOf(new MagickImageInfo(bytes));
    }

    private static PixelSize SizeOf(IMagickImageInfo image) => new((int)image.Width, (int)image.Height);

    private static PixelSize SizeOf(IMagickImage image) => new((int)image.Width, (int)image.Height);

    [Theory]
    [InlineData("thumbnail.jpg", 533, 300)]
    [InlineData("preview.jpg", 1920, 1080)]
    public async Task InvokeAsync_VideoItem_WritesItsPosterAtThePhotoBoundsAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        var (_, fixture) = await IngestVideoFrameAsync(3840, 2160);

        (await SizeOfAsync(fixture, proxyFileName)).Should().Be(new PixelSize(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("thumbnail.jpg")]
    [InlineData("preview.jpg")]
    public async Task InvokeAsync_VideoFrameSmallerThanTheBounds_KeepsItsSizeAsync(string proxyFileName)
    {
        var (_, fixture) = await IngestVideoFrameAsync(240, 160);

        (await SizeOfAsync(fixture, proxyFileName)).Should().Be(new PixelSize(240, 160));
    }

    [Fact]
    public async Task InvokeAsync_VideoItem_StagesThumbnailAndPreviewWithABlurhashAsync()
    {
        var (context, _) = await IngestVideoFrameAsync(3840, 2160);

        context.ProxyFiles().Select(p => (p.ProxyType, p.ProxyPath)).Should().BeEquivalentTo(
            [(ProxyType.Thumbnail, "ab/cd/thumbnail.jpg"), (ProxyType.FullPreview, "ab/cd/preview.jpg")]);
        context.Blurhash.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task InvokeAsync_VideoFrameFails_FailsWithoutProxiesOrNextAsync()
    {
        var fixture = new TestFixture();
        fixture.FrameExtractor.ExtractAsync(Arg.Any<VideoInput>(), Arg.Any<CancellationToken>())
            .Returns<UprightImage>(_ => throw new FfmpegException("FFmpeg read no frame from /data/originals/mira/clip.mov."));
        var context = MakeVideoContext(fixture.FileSystem);
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        var act = () => fixture.Build().InvokeAsync(context, NextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<FfmpegException>();
        context.ProxyFiles().Should().BeEmpty();
        context.Blurhash.Should().BeNull();
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task InvokeAsync_VideoItem_ReturnsThePostersMemoryBeforeTheNextStepAsync()
    {
        var fixture = new TestFixture();
        var memory = Substitute.For<IDisposable>();
        fixture.FrameExtractor.ExtractAsync(Arg.Any<VideoInput>(), Arg.Any<CancellationToken>())
            .Returns(_ => new UprightImage(new MagickImage(MagickColors.Black, 4, 4), memory));
        var next = Substitute.For<IngestionDelegate>();
        var context = MakeVideoContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, next, CancellationToken.None);

        Received.InOrder(() =>
        {
            memory.Dispose();
            _ = next.Invoke(context, CancellationToken.None);
        });
    }

    // ==========================================================================
    // Downscale chain
    // ==========================================================================

    private const int SourceWidth = 160;
    private const int SourceHeight = 80;

    private sealed class RecordingGenerator(
        string fileName, ProxyBound bound, List<string> events, List<(string Name, PixelSize Size, Corner Marker)> received)
        : IImageProxyGenerator
    {
        public string FileName => fileName;
        public ProxyType ProxyType => ProxyType.Thumbnail;
        public ProxyBound Bound => bound;

        public async Task<byte[]> GenerateAsync(UprightImage image, CancellationToken ct)
        {
            events.Add($"start {fileName}");
            received.Add((fileName, image.Size, TestImages.MarkedCorner(image.Pixels)));
            using var blue = new MagickImage(MagickColors.Blue, image.Pixels.Width, image.Pixels.Height);
            image.Pixels.Composite(blue, CompositeOperator.Copy);
            await Task.Yield();
            events.Add($"end {fileName}");
            return [0x01];
        }
    }

    [Fact]
    public async Task InvokeAsync_Generators_RunOneAtATimeLargestFirstEachOnItsOwnShrunkCopyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(TestImages.MarkedJpegWithOrientation(1, SourceWidth, SourceHeight)));
        var events = new List<string>();
        var received = new List<(string Name, PixelSize Size, Corner Marker)>();
        IImageProxyGenerator[] generators =
        [
            new RecordingGenerator("small", new ProxyBound(ProxyEdge.LongEdge, 8), events, received),
            new RecordingGenerator("large", new ProxyBound(ProxyEdge.LongEdge, 60), events, received),
            new RecordingGenerator("medium", new ProxyBound(ProxyEdge.ShortEdge, 10), events, received),
        ];

        await fixture.Build(generators).InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        events.Should().Equal(
            "start large", "end large", "start medium", "end medium", "start small", "end small");
        received.Should().Equal(
            ("large", new PixelSize(60, 30), Corner.TopLeft),
            ("medium", new PixelSize(20, 10), Corner.TopLeft),
            ("small", new PixelSize(8, 4), Corner.TopLeft));
    }

    [Fact]
    public async Task InvokeAsync_Blurhash_TakesItsTurnInTheLargestFirstChainOnItsOwnCopyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(TestImages.MarkedJpegWithOrientation(1, SourceWidth, SourceHeight)));
        var events = new List<string>();
        var received = new List<(string Name, PixelSize Size, Corner Marker)>();
        fixture.ImageProcessor.ComputeBlurhashAsync(Arg.Any<UprightImage>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var image = call.Arg<UprightImage>();
                events.Add("blurhash");
                received.Add(("blurhash", image.Size, TestImages.MarkedCorner(image.Pixels)));
                image.Pixels.Flop();
                return "hash";
            });
        IImageProxyGenerator[] generators =
        [
            new RecordingGenerator("small", new ProxyBound(ProxyEdge.LongEdge, 8), events, received),
            new RecordingGenerator("large", new ProxyBound(ProxyEdge.LongEdge, 60), events, received),
        ];
        var encoder = new BlurhashEncoder(
            fixture.ImageProcessor, Options.Create(new WorkerSettings { BlurhashSampleLongEdge = 20 }));

        await fixture.Build(generators, encoder).InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        events.Should().Equal("start large", "end large", "blurhash", "start small", "end small");
        received.Should().Equal(
            ("large", new PixelSize(60, 30), Corner.TopLeft),
            ("blurhash", new PixelSize(20, 10), Corner.TopLeft),
            ("small", new PixelSize(8, 4), Corner.TopLeft));
    }

    // ==========================================================================
    // Sizing and orientation (real processor)
    // ==========================================================================

    private static readonly WorkerSettings SmallProxySettings = new() { PreviewLongEdge = 100, ThumbnailShortEdge = 40 };

    public static TheoryData<string, ushort, int, int, Corner> OrientedProxies()
    {
        (ushort Orientation, bool Portrait, Corner Marker)[] orientations =
        [
            (1, false, Corner.TopLeft),
            (2, false, Corner.TopRight),
            (3, false, Corner.BottomRight),
            (4, false, Corner.BottomLeft),
            (5, true, Corner.TopLeft),
            (6, true, Corner.TopRight),
            (7, true, Corner.BottomRight),
            (8, true, Corner.BottomLeft),
        ];
        var data = new TheoryData<string, ushort, int, int, Corner>();
        foreach (var (orientation, portrait, marker) in orientations)
        {
            data.Add("thumbnail.jpg", orientation, portrait ? 40 : 80, portrait ? 80 : 40, marker);
            data.Add("preview.jpg", orientation, portrait ? 50 : 100, portrait ? 100 : 50, marker);
        }

        return data;
    }

    private static async Task<MagickImage> GenerateWithRealProcessorAsync(
        byte[] source, WorkerSettings settings, string proxyFileName)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(source));
        var processor = new MagickImageProcessor(Options.Create(settings));

        await fixture.Build(processor, settings).InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return new MagickImage(bytes);
    }

    [Theory]
    [MemberData(nameof(OrientedProxies))]
    public async Task InvokeAsync_OrientedJpeg_WritesUprightProxyBoundedOnItsEdgeAsync(
        string proxyFileName, ushort orientation, int expectedWidth, int expectedHeight, Corner expectedMarker)
    {
        using var proxy = await GenerateWithRealProcessorAsync(
            TestImages.MarkedJpegWithOrientation(orientation, SourceWidth, SourceHeight), SmallProxySettings, proxyFileName);

        SizeOf(proxy).Should().Be(new PixelSize(expectedWidth, expectedHeight));
        TestImages.MarkedCorner(proxy).Should().Be(expectedMarker);
        proxy.GetExifProfile().Should().BeNull();
    }

    [Theory]
    [InlineData("thumbnail.jpg", 120, 60)]
    [InlineData("preview.jpg", 100, 50)]
    public async Task InvokeAsync_ThumbnailLargerThanPreview_StillSizesEachFromEnoughPixelsAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        var settings = new WorkerSettings { PreviewLongEdge = 100, ThumbnailShortEdge = 60 };

        using var proxy = await GenerateWithRealProcessorAsync(
            TestImages.MarkedJpegWithOrientation(1, SourceWidth, SourceHeight), settings, proxyFileName);

        SizeOf(proxy).Should().Be(new PixelSize(expectedWidth, expectedHeight));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_DecodesWithEveryProxyBoundAndTheBlurhashSampleBoundAsync()
    {
        var fixture = new TestFixture();
        var settings = new WorkerSettings { ThumbnailShortEdge = 30, PreviewLongEdge = 200, BlurhashSampleLongEdge = 20 };

        await fixture.Build(settings: settings).InvokeAsync(MakeContext(fixture.FileSystem), NoOpNextAsync, CancellationToken.None);

        fixture.Decoder.Bounds.Should().ContainSingle().Which.Should().Equal(
            new ProxyBound(ProxyEdge.ShortEdge, 30),
            new ProxyBound(ProxyEdge.LongEdge, 200),
            new ProxyBound(ProxyEdge.LongEdge, 20));
    }

    private static WorkerSettings LargeJpegSettings => new() { PreviewLongEdge = 200, ThumbnailShortEdge = 30 };

    public static TheoryData<string, ushort, int, int> LargeJpegProxies()
    {
        var data = new TheoryData<string, ushort, int, int>();
        for (ushort orientation = 1; orientation <= 8; orientation++)
        {
            // 960x640 stored: the preview is 200 by 640 * 200 / 960 = 133.3, the thumbnail 960 * 30 / 640 = 45 by 30.
            var portrait = orientation >= 5;
            data.Add("preview.jpg", orientation, portrait ? 133 : 200, portrait ? 200 : 133);
            data.Add("thumbnail.jpg", orientation, portrait ? 30 : 45, portrait ? 45 : 30);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(LargeJpegProxies))]
    public async Task InvokeAsync_LargeJpeg_WritesProxiesAtExactlyTheirBoundsAsync(
        string proxyFileName, ushort orientation, int expectedWidth, int expectedHeight)
    {
        using var proxy = await GenerateWithRealProcessorAsync(
            TestImages.MarkedJpegWithOrientation(orientation, 960, 640), LargeJpegSettings, proxyFileName);

        SizeOf(proxy).Should().Be(new PixelSize(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData(1, "thumbnail.jpg", 355, 30)]
    [InlineData(1, "preview.jpg", 200, 17)]
    [InlineData(6, "thumbnail.jpg", 30, 355)]
    [InlineData(6, "preview.jpg", 17, 200)]
    public async Task InvokeAsync_PanoramaJpeg_FillsTheThumbnailsShortEdgeAsync(
        ushort orientation, string proxyFileName, int expectedWidth, int expectedHeight)
    {
        // 1200x100 decodes at 3/8, 450x38 (37.5 rounded up): the thumbnail is 450 * 30 / 38 = 355.3 by 30,
        // the preview 200 by 38 * 200 / 450 = 16.9.
        using var proxy = await GenerateWithRealProcessorAsync(
            TestImages.MarkedJpegWithOrientation(orientation, 1200, 100), LargeJpegSettings, proxyFileName);

        SizeOf(proxy).Should().Be(new PixelSize(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("thumbnail.jpg")]
    [InlineData("preview.jpg")]
    public async Task InvokeAsync_SourceSmallerThanBounds_KeepsSourceSizeAsync(string proxyFileName)
    {
        using var proxy = await GenerateWithRealProcessorAsync(
            TestImages.MarkedJpegWithOrientation(1, 32, 16), new WorkerSettings(), proxyFileName);

        SizeOf(proxy).Should().Be(new PixelSize(32, 16));
    }

    // ==========================================================================
    // CanInvoke
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_LivePhotoPairItem_GeneratesProxyFilesAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.heic", new MockFileData(TestFixture.MinimalPng));
        var context = IngestionContexts.Of(
            new LivePhotoPairItem("/data/originals/mira/photo.heic", "photo.heic", "/data/originals/mira/photo.mov", "photo.mov"),
            files: fixture.FileSystem,
            config: new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
            assetId: Guid.NewGuid(),
            contentHash: "0123456789abcdef",
            secondaryHash: "fedcba9876543210");

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().HaveCount(2);
        context.Blurhash.Should().Be("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");
        await fixture.FrameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_SetsCorrectSizeBytesOnEachProxyFileAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Single(p => p.ProxyType == ProxyType.Thumbnail).SizeBytes.Should().Be(2);
        context.ProxyFiles().Single(p => p.ProxyType == ProxyType.FullPreview).SizeBytes.Should().Be(2);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AssignsProxyFileIdsFromGuidFactoryAsync()
    {
        var fixture = new TestFixture();
        var expectedId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        fixture.GuidFactory.NewGuid().Returns(expectedId);
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.Id.Should().Be(expectedId));
    }

    // ==========================================================================
    // HEIC
    // ==========================================================================

    private static readonly WorkerSettings HeicProxySettings = new() { PreviewLongEdge = 400, ThumbnailShortEdge = 150 };

    private static byte[] Fixture(string name) => EmbeddedFixtures.Read(name);

    // The maintainer's stripped iPhone photo: stored 4032x3024 as a tile grid, irot 270, EXIF orientation 6,
    // a Display P3 profile.
    private static byte[] IphoneHeic() => Fixture("iphone-4732.heic");

    // Its stored pixels, unrotated, as macOS sips renders them at 64x48.
    private static MagickImage StoredPixelsTurnedByIrot()
    {
        var stored = new MagickImage(Fixture("iphone-4732-stored.png"));
        stored.Rotate(90);
        return stored;
    }

    private static double MeanGridDistance(MagickImage image, MagickImage reference)
    {
        using var a = Grid(image);
        using var b = Grid(reference);
        var total = 0;
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                var (p, q) = (TestImages.ColourAt(a, x, y), TestImages.ColourAt(b, x, y));
                total += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B);
            }
        }

        return total / 12.0;
    }

    private static MagickImage Grid(MagickImage image)
    {
        var grid = (MagickImage)image.Clone();
        grid.Resize(new MagickGeometry(3, 4) { IgnoreAspectRatio = true });
        return grid;
    }

    private static byte[] WithExifOrientation(byte orientation)
    {
        byte[] entry = [0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 6];
        var heic = IphoneHeic();
        var offsets = Enumerable.Range(0, heic.Length - entry.Length + 1)
            .Where(i => heic.AsSpan(i, entry.Length).SequenceEqual(entry))
            .ToArray();
        offsets.Should().ContainSingle("the fixture has one big-endian EXIF orientation entry");
        heic[offsets[0] + entry.Length - 1] = orientation;
        ImageMetadataReader.ReadMetadata(new MemoryStream(heic))
            .OfType<ExifIfd0Directory>().Single()
            .GetUInt16(ExifDirectoryBase.TagOrientation).Should().Be(orientation);
        return heic;
    }

    private static async Task<IngestionContext> IngestWithRealProcessorAsync(byte[] source, TestFixture fixture)
    {
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(source));
        var processor = new MagickImageProcessor(Options.Create(HeicProxySettings));
        var context = MakeContext(fixture.FileSystem);

        await fixture.Build(processor, HeicProxySettings).InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        return context;
    }

    private static async Task<MagickImage> HeicProxyAsync(byte[] source, string proxyFileName)
    {
        var fixture = new TestFixture();
        await IngestWithRealProcessorAsync(source, fixture);
        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return new MagickImage(bytes);
    }

    [Theory]
    [InlineData("thumbnail.jpg", 150, 200)]
    [InlineData("preview.jpg", 300, 400)]
    public async Task InvokeAsync_IphoneHeic_WritesUprightPortraitProxyBoundedOnItsEdgeAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        using var proxy = await HeicProxyAsync(IphoneHeic(), proxyFileName);
        using var expected = StoredPixelsTurnedByIrot();

        SizeOf(proxy).Should().Be(new PixelSize(expectedWidth, expectedHeight));
        MeanGridDistance(proxy, expected).Should().BeLessThan(15, "a wrong turn or mirror measures 33 or more");
    }

    [Fact]
    public async Task InvokeAsync_IphoneHeicWithExifOrientation6_KeepsOnlyItsColourProfileOnTheProxyAsync()
    {
        using var proxy = await HeicProxyAsync(IphoneHeic(), "preview.jpg");

        proxy.ProfileNames.Should().Equal("icc");
        proxy.GetColorProfile()!.ColorSpace.Should().Be(ColorSpace.sRGB);
        proxy.GetColorProfile()!.ToByteArray().Should().HaveCount(536);
    }

    [Fact]
    public async Task InvokeAsync_IphoneHeic_PutsABlurhashOnTheContextAsync()
    {
        var context = await IngestWithRealProcessorAsync(IphoneHeic(), new TestFixture());

        context.Blurhash.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task InvokeAsync_HeicWhoseExifDisagreesWithItsContainerRotation_FollowsTheContainerAsync(ushort orientation)
    {
        using var proxy = await HeicProxyAsync(WithExifOrientation((byte)orientation), "preview.jpg");
        using var expected = StoredPixelsTurnedByIrot();

        SizeOf(proxy).Should().Be(new PixelSize(300, 400));
        MeanGridDistance(proxy, expected).Should().BeLessThan(15);
    }

    [Theory]
    [InlineData("iphone-4732.heic", 4096)]
    [InlineData("iphone-4732.heic", 1_258_027)]
    [InlineData("burst-4386.jpg", 28_941)]
    [InlineData("exif-image.webp", 42)]
    public async Task InvokeAsync_TruncatedPhoto_FailsWithoutProxiesOrTheNextStepAsync(string fixtureName, int length)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(Fixture(fixtureName)[..length]));
        var context = MakeContext(fixture.FileSystem);
        var next = Substitute.For<IngestionDelegate>();

        var act = () => fixture.Build().InvokeAsync(context, next, CancellationToken.None);

        await act.Should().ThrowAsync<IncompleteImageException>();
        context.ProxyFiles().Should().BeEmpty();
        fixture.FileSystem.AllFiles.Should().Equal("/data/originals/mira/photo.jpg");
        await next.DidNotReceiveWithAnyArgs().Invoke(default!, TestContext.Current.CancellationToken);
    }
}
