using Anichron.Core;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System.IO.Abstractions.TestingHelpers;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class ImageProxyMiddlewareTests
{
    private sealed class TestFixture
    {
        internal static readonly byte[] MinimalPng = CreateMinimalPng();

        private static byte[] CreateMinimalPng()
        {
            using var img = new Image<Rgb24>(1, 1);
            using var ms = new MemoryStream();
            img.SaveAsPng(ms);
            return ms.ToArray();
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

            ImageProcessor.EncodeThumbnailAsync(Arg.Any<Image<Rgb24>>(), Arg.Any<CancellationToken>())
                .Returns([0x01, 0x02]);
            ImageProcessor.EncodeFullPreviewAsync(Arg.Any<Image<Rgb24>>(), Arg.Any<CancellationToken>())
                .Returns([0x03, 0x04]);
            ImageProcessor.ComputeBlurhashAsync(Arg.Any<Image<Rgb24>>(), Arg.Any<CancellationToken>())
                .Returns("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");

            DirectoryStrategy.GetDirectory(Arg.Any<Guid>(), Arg.Any<string>()).Returns("ab/cd");
        }

        public IClock Clock { get; }
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        public IProxyDirectoryStrategy DirectoryStrategy { get; } = Substitute.For<IProxyDirectoryStrategy>();
        public IVideoFrameExtractor FrameExtractor { get; } = Substitute.For<IVideoFrameExtractor>();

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
                       new UprightImageSource(
                           new UprightImageDecoder(new MagickHeifDecoder(), new ImageSharpUprightDecoder()),
                           FrameExtractor,
                           FileSystem),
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

    private static IngestionContext MakeContext(IngestionItem? item = null)
        => new()
        {
            Item = item ?? new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
            AttemptId = Guid.NewGuid(),
            AssetId = Guid.NewGuid(),
            ContentHash = "0123456789abcdef",
            SecondaryHash = "fedcba9876543210",
        };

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

        await fixture.Build().InvokeAsync(MakeContext(), NextAsync, CancellationToken.None);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsTwoProxyFilesToContextAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().HaveCount(2);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsThumbnailProxyAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().ContainSingle(p => p.ProxyType == ProxyType.Thumbnail);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_AddsFullPreviewProxyAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().ContainSingle(p => p.ProxyType == ProxyType.FullPreview);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_PutsTheBlurhashOnTheContextAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.Blurhash.Should().Be("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyPathsStartWithStrategyDirectoryAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.ProxyPath.Should().StartWith("ab/cd"));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyFilesHaveContextAssetIdAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.AssetId.Should().Be(context.AssetId));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_ProxyFilesHaveCreatedAtFromClockAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().AllSatisfy(p => p.CreatedAt.Should().Be(fixture.Now));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesThumbnailFileToDiskAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg").Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesPreviewFileToDiskAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.FileExists("/data/proxies/ab/cd/preview.jpg").Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_WritesOnlyTheThumbnailAndPreviewFilesAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.AllFiles.Where(path => path.StartsWith("/data/proxies/", StringComparison.Ordinal))
            .Should().BeEquivalentTo("/data/proxies/ab/cd/thumbnail.jpg", "/data/proxies/ab/cd/preview.jpg");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_DerivesDirectoryFromConfigIdAndContentHashAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        // Not the asset id, and not the Live Photo secondary hash ("fedcba9876543210").
        fixture.DirectoryStrategy.Received(1).GetDirectory(context.Config.Id, "0123456789abcdef");
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_LeavesNoTemporaryFilesOnDiskAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        fixture.FileSystem.AllFiles.Should().NotContain(path => path.EndsWith(".tmp"));
    }

    [Fact]
    public async Task InvokeAsync_UnreadableOriginal_FailsWithoutProxiesOrNextAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData([0x00, 0x01, 0x02, 0x03]));
        var context = MakeContext();
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        var act = () => fixture.Build().InvokeAsync(context, NextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<UnknownImageFormatException>();
        context.ProxyFiles().Should().BeEmpty();
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task InvokeAsync_GeneratorThrows_DropsTemporaryFileAsync()
    {
        var fixture = new TestFixture();
        fixture.ImageProcessor.EncodeThumbnailAsync(Arg.Any<Image<Rgb24>>(), Arg.Any<CancellationToken>())
            .Returns<byte[]>(_ => throw new InvalidOperationException("boom"));

        var act = () => fixture.Build().InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        fixture.FileSystem.AllFiles.Should().NotContain(path => path.EndsWith(".tmp"));
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_NeverExtractsAVideoFrameAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        await fixture.FrameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    // ==========================================================================
    // Standalone video: the poster
    // ==========================================================================

    private static IngestionContext MakeVideoContext()
        => MakeContext(new SingleFileItem("/data/originals/mira/clip.mov", "clip.mov", MediaType.Video));

    private static async Task<(IngestionContext Context, TestFixture Fixture)> IngestVideoFrameAsync(int width, int height)
    {
        var fixture = new TestFixture();
        fixture.FrameExtractor.ExtractAsync("/data/originals/mira/clip.mov", Arg.Any<CancellationToken>())
            .Returns(_ => new Image<Rgb24>(width, height));
        var settings = new WorkerSettings();
        var context = MakeVideoContext();

        await fixture.Build(new ImageSharpProcessor(Options.Create(settings)), settings)
            .InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        return (context, fixture);
    }

    private static async Task<Size> SizeOfAsync(TestFixture fixture, string proxyFileName)
    {
        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return Image.Identify(bytes).Size;
    }

    [Theory]
    [InlineData("thumbnail.jpg", 533, 300)]
    [InlineData("preview.jpg", 1920, 1080)]
    public async Task InvokeAsync_VideoItem_WritesItsPosterAtThePhotoBoundsAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        var (_, fixture) = await IngestVideoFrameAsync(3840, 2160);

        (await SizeOfAsync(fixture, proxyFileName)).Should().Be(new Size(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("thumbnail.jpg")]
    [InlineData("preview.jpg")]
    public async Task InvokeAsync_VideoFrameSmallerThanTheBounds_KeepsItsSizeAsync(string proxyFileName)
    {
        var (_, fixture) = await IngestVideoFrameAsync(240, 160);

        (await SizeOfAsync(fixture, proxyFileName)).Should().Be(new Size(240, 160));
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
        fixture.FrameExtractor.ExtractAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Image<Rgb24>>(_ => throw new FfmpegException("FFmpeg read no frame from /data/originals/mira/clip.mov."));
        var context = MakeVideoContext();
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

    // ==========================================================================
    // Downscale chain
    // ==========================================================================

    private const int SourceWidth = 160;
    private const int SourceHeight = 80;

    private sealed class RecordingGenerator(
        string fileName, ProxyBound bound, List<string> events, List<(string Name, Size Size, Corner Marker)> received)
        : IImageProxyGenerator
    {
        public string FileName => fileName;
        public ProxyType ProxyType => ProxyType.Thumbnail;
        public ProxyBound Bound => bound;

        public async Task<byte[]> GenerateAsync(Image<Rgb24> image, CancellationToken ct)
        {
            events.Add($"start {fileName}");
            received.Add((fileName, image.Size, MarkedCorner(image)));
            image.ProcessPixelRows(rows =>
            {
                for (var y = 0; y < rows.Height; y++)
                    rows.GetRowSpan(y).Fill(Color.Blue.ToPixel<Rgb24>());
            });
            await Task.Yield();
            events.Add($"end {fileName}");
            return [0x01];
        }
    }

    [Fact]
    public async Task InvokeAsync_Generators_RunOneAtATimeLargestFirstEachOnItsOwnShrunkCopyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(MarkedJpegWithOrientation(ExifOrientationMode.TopLeft)));
        var events = new List<string>();
        var received = new List<(string Name, Size Size, Corner Marker)>();
        IImageProxyGenerator[] generators =
        [
            new RecordingGenerator("small", new ProxyBound(ProxyEdge.LongEdge, 8), events, received),
            new RecordingGenerator("large", new ProxyBound(ProxyEdge.LongEdge, 60), events, received),
            new RecordingGenerator("medium", new ProxyBound(ProxyEdge.ShortEdge, 10), events, received),
        ];

        await fixture.Build(generators).InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        events.Should().Equal(
            "start large", "end large", "start medium", "end medium", "start small", "end small");
        received.Should().Equal(
            ("large", new Size(60, 30), Corner.TopLeft),
            ("medium", new Size(20, 10), Corner.TopLeft),
            ("small", new Size(8, 4), Corner.TopLeft));
    }

    [Fact]
    public async Task InvokeAsync_Blurhash_TakesItsTurnInTheLargestFirstChainOnItsOwnCopyAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(MarkedJpegWithOrientation(ExifOrientationMode.TopLeft)));
        var events = new List<string>();
        var received = new List<(string Name, Size Size, Corner Marker)>();
        fixture.ImageProcessor.ComputeBlurhashAsync(Arg.Any<Image<Rgb24>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var image = call.Arg<Image<Rgb24>>();
                events.Add("blurhash");
                received.Add(("blurhash", image.Size, MarkedCorner(image)));
                image.Mutate(x => x.Flip(FlipMode.Horizontal));
                return "hash";
            });
        IImageProxyGenerator[] generators =
        [
            new RecordingGenerator("small", new ProxyBound(ProxyEdge.LongEdge, 8), events, received),
            new RecordingGenerator("large", new ProxyBound(ProxyEdge.LongEdge, 60), events, received),
        ];
        var encoder = new BlurhashEncoder(
            fixture.ImageProcessor, Options.Create(new WorkerSettings { BlurhashSampleLongEdge = 20 }));

        await fixture.Build(generators, encoder).InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        events.Should().Equal("start large", "end large", "blurhash", "start small", "end small");
        received.Should().Equal(
            ("large", new Size(60, 30), Corner.TopLeft),
            ("blurhash", new Size(20, 10), Corner.TopLeft),
            ("small", new Size(8, 4), Corner.TopLeft));
    }

    // ==========================================================================
    // Sizing and orientation (real processor)
    // ==========================================================================

    public enum Corner { TopLeft = 0, TopRight = 1, BottomRight = 2, BottomLeft = 3 }

    private static readonly WorkerSettings SmallProxySettings = new() { PreviewLongEdge = 100, ThumbnailShortEdge = 40 };

    public static TheoryData<string, ushort, int, int, Corner> OrientedProxies()
    {
        (ushort Orientation, bool Portrait, Corner Marker)[] orientations =
        [
            (ExifOrientationMode.TopLeft, false, Corner.TopLeft),
            (ExifOrientationMode.TopRight, false, Corner.TopRight),
            (ExifOrientationMode.BottomRight, false, Corner.BottomRight),
            (ExifOrientationMode.BottomLeft, false, Corner.BottomLeft),
            (ExifOrientationMode.LeftTop, true, Corner.TopLeft),
            (ExifOrientationMode.RightTop, true, Corner.TopRight),
            (ExifOrientationMode.RightBottom, true, Corner.BottomRight),
            (ExifOrientationMode.LeftBottom, true, Corner.BottomLeft),
        ];
        var data = new TheoryData<string, ushort, int, int, Corner>();
        foreach (var (orientation, portrait, marker) in orientations)
        {
            data.Add("thumbnail.jpg", orientation, portrait ? 40 : 80, portrait ? 80 : 40, marker);
            data.Add("preview.jpg", orientation, portrait ? 50 : 100, portrait ? 100 : 50, marker);
        }

        return data;
    }

    private static byte[] MarkedJpegWithOrientation(ushort orientation, int width = SourceWidth, int height = SourceHeight)
    {
        using var img = new Image<Rgb24>(width, height, Color.Black.ToPixel<Rgb24>());
        img.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < height / 2; y++)
                rows.GetRowSpan(y)[..(width / 2)].Fill(Color.Red.ToPixel<Rgb24>());
        });
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        img.Metadata.ExifProfile = exif;
        using var ms = new MemoryStream();
        img.SaveAsJpeg(ms);
        return ms.ToArray();
    }

    private static Corner MarkedCorner(Image<Rgb24> image)
    {
        var (left, right) = (image.Width / 4, image.Width * 3 / 4);
        var (top, bottom) = (image.Height / 4, image.Height * 3 / 4);
        (Corner Corner, int X, int Y)[] centres =
        [
            (Corner.TopLeft, left, top),
            (Corner.TopRight, right, top),
            (Corner.BottomRight, right, bottom),
            (Corner.BottomLeft, left, bottom),
        ];
        return centres.Single(c => image[c.X, c.Y].R > 128).Corner;
    }

    private static async Task<Image<Rgb24>> GenerateWithRealProcessorAsync(
        byte[] source, WorkerSettings settings, string proxyFileName)
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.jpg", new MockFileData(source));
        var processor = new ImageSharpProcessor(Options.Create(settings));

        await fixture.Build(processor, settings).InvokeAsync(MakeContext(), NoOpNextAsync, CancellationToken.None);

        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return Image.Load<Rgb24>(bytes);
    }

    [Theory]
    [MemberData(nameof(OrientedProxies))]
    public async Task InvokeAsync_OrientedJpeg_WritesUprightProxyBoundedOnItsEdgeAsync(
        string proxyFileName, ushort orientation, int expectedWidth, int expectedHeight, Corner expectedMarker)
    {
        using var proxy = await GenerateWithRealProcessorAsync(
            MarkedJpegWithOrientation(orientation), SmallProxySettings, proxyFileName);

        proxy.Size.Should().Be(new Size(expectedWidth, expectedHeight));
        MarkedCorner(proxy).Should().Be(expectedMarker);
        var tag = proxy.Metadata.ExifProfile?.TryGetValue(ExifTag.Orientation, out var value) == true
            ? value.Value
            : ExifOrientationMode.TopLeft;
        tag.Should().Be(ExifOrientationMode.TopLeft);
    }

    [Theory]
    [InlineData("thumbnail.jpg", 120, 60)]
    [InlineData("preview.jpg", 100, 50)]
    public async Task InvokeAsync_ThumbnailLargerThanPreview_StillSizesEachFromEnoughPixelsAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        var settings = new WorkerSettings { PreviewLongEdge = 100, ThumbnailShortEdge = 60 };

        using var proxy = await GenerateWithRealProcessorAsync(
            MarkedJpegWithOrientation(ExifOrientationMode.TopLeft), settings, proxyFileName);

        proxy.Size.Should().Be(new Size(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData("thumbnail.jpg")]
    [InlineData("preview.jpg")]
    public async Task InvokeAsync_SourceSmallerThanBounds_KeepsSourceSizeAsync(string proxyFileName)
    {
        using var proxy = await GenerateWithRealProcessorAsync(
            MarkedJpegWithOrientation(ExifOrientationMode.TopLeft, 32, 16), new WorkerSettings(), proxyFileName);

        proxy.Size.Should().Be(new Size(32, 16));
    }

    // ==========================================================================
    // CanInvoke
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_LivePhotoPairItem_GeneratesProxyFilesAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/originals/mira/photo.heic", new MockFileData(TestFixture.MinimalPng));
        var context = new IngestionContext
        {
            Item = new LivePhotoPairItem("/data/originals/mira/photo.heic", "photo.heic", "/data/originals/mira/photo.mov", "photo.mov"),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
            AttemptId = Guid.NewGuid(),
            AssetId = Guid.NewGuid(),
            ContentHash = "0123456789abcdef",
            SecondaryHash = "fedcba9876543210",
        };

        await fixture.Build().InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        context.ProxyFiles().Should().HaveCount(2);
        context.Blurhash.Should().Be("LGFFaXYk^6#M@-5c,1J5@[or[Q6.");
        await fixture.FrameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task InvokeAsync_ImageItem_SetsCorrectSizeBytesOnEachProxyFileAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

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
        var context = MakeContext();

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
    private static Image<Rgb24> StoredPixelsTurnedByIrot()
    {
        var stored = Image.Load<Rgb24>(Fixture("iphone-4732-stored.png"));
        stored.Mutate(x => x.Rotate(RotateMode.Rotate90));
        return stored;
    }

    private static double MeanGridDistance(Image<Rgb24> image, Image<Rgb24> reference)
    {
        using var a = image.Clone(x => x.Resize(3, 4));
        using var b = reference.Clone(x => x.Resize(3, 4));
        var total = 0;
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 3; x++)
                total += Math.Abs(a[x, y].R - b[x, y].R) + Math.Abs(a[x, y].G - b[x, y].G) + Math.Abs(a[x, y].B - b[x, y].B);
        }

        return total / 12.0;
    }

    private static byte[] Patched(int offset, string ascii)
    {
        var heic = IphoneHeic();
        Encoding.ASCII.GetBytes(ascii).CopyTo(heic, offset);
        return heic;
    }

    private static byte[] WithMajorBrand(string brand) => Patched(8, brand);

    private static byte[] WithBoxType(string boxType) => Patched(4, boxType);

    private static byte[] WithExifOrientation(byte orientation)
    {
        byte[] entry = [0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)ExifOrientationMode.RightTop];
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
        var processor = new ImageSharpProcessor(Options.Create(HeicProxySettings));
        var context = MakeContext();

        await fixture.Build(processor, HeicProxySettings).InvokeAsync(context, NoOpNextAsync, CancellationToken.None);

        return context;
    }

    private static async Task<Image<Rgb24>> HeicProxyAsync(byte[] source, string proxyFileName)
    {
        var fixture = new TestFixture();
        await IngestWithRealProcessorAsync(source, fixture);
        var bytes = await fixture.FileSystem.File.ReadAllBytesAsync(
            $"/data/proxies/ab/cd/{proxyFileName}", TestContext.Current.CancellationToken);
        return Image.Load<Rgb24>(bytes);
    }

    private static async Task<Size> ProxySizeAsync(byte[] source, string proxyFileName)
    {
        using var proxy = await HeicProxyAsync(source, proxyFileName);
        return proxy.Size;
    }

    [Theory]
    [InlineData("thumbnail.jpg", 150, 200)]
    [InlineData("preview.jpg", 300, 400)]
    public async Task InvokeAsync_IphoneHeic_WritesUprightPortraitProxyBoundedOnItsEdgeAsync(
        string proxyFileName, int expectedWidth, int expectedHeight)
    {
        using var proxy = await HeicProxyAsync(IphoneHeic(), proxyFileName);
        using var expected = StoredPixelsTurnedByIrot();

        proxy.Size.Should().Be(new Size(expectedWidth, expectedHeight));
        MeanGridDistance(proxy, expected).Should().BeLessThan(15, "a wrong turn or mirror measures 33 or more");
    }

    [Fact]
    public async Task InvokeAsync_IphoneHeic_KeepsItsColourProfileOnTheProxyAsync()
    {
        using var proxy = await HeicProxyAsync(IphoneHeic(), "preview.jpg");

        proxy.Metadata.IccProfile.Should().NotBeNull();
        proxy.Metadata.IccProfile.Header.DataColorSpace.Should().Be(SixLabors.ImageSharp.Metadata.Profiles.Icc.IccColorSpaceType.Rgb);
        proxy.Metadata.IccProfile.ToByteArray().Should().HaveCount(536);
    }

    [Fact]
    public async Task InvokeAsync_IphoneHeic_PutsABlurhashOnTheContextAsync()
    {
        var context = await IngestWithRealProcessorAsync(IphoneHeic(), new TestFixture());

        context.Blurhash.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(ExifOrientationMode.TopLeft)]
    [InlineData(ExifOrientationMode.BottomRight)]
    public async Task InvokeAsync_HeicWhoseExifDisagreesWithItsContainerRotation_FollowsTheContainerAsync(ushort orientation)
    {
        using var proxy = await HeicProxyAsync(WithExifOrientation((byte)orientation), "preview.jpg");
        using var expected = StoredPixelsTurnedByIrot();

        proxy.Size.Should().Be(new Size(300, 400));
        MeanGridDistance(proxy, expected).Should().BeLessThan(15);
    }

    [Theory]
    [InlineData("heix")]
    [InlineData("mif1")]
    public async Task InvokeAsync_HeifStillBrand_IsDecodedAsHeifAsync(string brand)
    {
        var size = await ProxySizeAsync(WithMajorBrand(brand), "preview.jpg");

        size.Should().Be(new Size(300, 400));
    }

    [Fact]
    public async Task InvokeAsync_AvifBrand_IsNotDecodedAsHeifAsync()
    {
        var act = () => IngestWithRealProcessorAsync(WithMajorBrand("avif"), new TestFixture());

        await act.Should().ThrowAsync<UnknownImageFormatException>();
    }

    [Fact]
    public async Task InvokeAsync_HeicBrandOutsideAnFtypBox_IsNotDecodedAsHeifAsync()
    {
        var act = () => IngestWithRealProcessorAsync(WithBoxType("free"), new TestFixture());

        await act.Should().ThrowAsync<UnknownImageFormatException>();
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
        var context = MakeContext();
        var next = Substitute.For<IngestionDelegate>();

        var act = () => fixture.Build().InvokeAsync(context, next, CancellationToken.None);

        await act.Should().ThrowAsync<IncompleteImageException>();
        context.ProxyFiles().Should().BeEmpty();
        fixture.FileSystem.AllFiles.Should().Equal("/data/originals/mira/photo.jpg");
        await next.DidNotReceiveWithAnyArgs().Invoke(default!, TestContext.Current.CancellationToken);
    }
}
