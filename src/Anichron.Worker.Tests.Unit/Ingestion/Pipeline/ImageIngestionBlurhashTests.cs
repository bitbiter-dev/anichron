using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.Ingestion.Classification;
using Anichron.Worker.Tests.Unit.TestDoubles;
using ImageMagick;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Pipeline;

public sealed class ImageIngestionBlurhashTests
{
    private static byte[] Jpeg()
    {
        using var image = new MagickImage(MagickColors.CornflowerBlue, 32, 16);
        return image.ToByteArray(MagickFormat.Jpeg);
    }

    private sealed record Ingested(MediaAsset? Asset, IReadOnlyList<ProxyFile> ProxyRows, IEnumerable<string> ProxyFileNames);

    private static async Task<Ingested> IngestNewAsync(SingleFileItem item, MockFileSystem fileSystem, IVideoFrameExtractor frameExtractor)
    {
        var clock = Substitute.For<IClock>();
        var guids = Substitute.For<IGuidFactory>();
        guids.NewGuid().Returns(_ => Guid.NewGuid());
        var repository = Substitute.For<IMediaAssetRepository>();
        MediaAsset? persisted = null;
        repository.Add(Arg.Do<MediaAsset>(asset => persisted = asset));
        var proxyRows = new List<ProxyFile>();
        repository.AddProxyFiles(Arg.Do<IEnumerable<ProxyFile>>(proxyRows.AddRange));
        var options = Options.Create(new WorkerSettings());
        var processor = new MagickImageProcessor(options);
        var stagingWriter = new ProxyStagingWriter(fileSystem, clock, guids, new FakeLogger<ProxyStagingWriter>());
        var videoProcessor = Substitute.For<IVideoProcessor>();
        videoProcessor.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => fileSystem.File.WriteAllBytesAsync(call.ArgAt<string>(1), [0x01], CancellationToken.None));
        IIngestionMiddleware[] middlewares =
        [
            new ImageProxyMiddleware(
                [new ThumbnailGenerator(processor, options), new FullPreviewGenerator(processor, options)],
                new BlurhashEncoder(processor, options),
                new UprightImageSource(new MagickImageDecoder(), frameExtractor),
                new TwoLevelHexShardStrategy(),
                stagingWriter,
                fileSystem,
                new FakeLogger<ImageProxyMiddleware>()),
            new VideoProxyMiddleware(
                [new WebVideoGenerator(videoProcessor)],
                new TwoLevelHexShardStrategy(),
                stagingWriter,
                new FakeLogger<VideoProxyMiddleware>()),
            new PersistenceMiddleware(
                [
                    new NewContentWriter(
                        repository,
                        new SeenInStorage(clock, fileSystem),
                        new PairedMovResolver(
                            repository, new StoredContent(repository, Substitute.For<IBurstRepository>(), new SeenInStorage(clock, fileSystem), new FakeLogger<StoredContent>()),
                            new SeenInStorage(clock, fileSystem), guids, new FakeLogger<PairedMovResolver>()),
                        new PairedMovProxyWriter(
                            [], new TwoLevelHexShardStrategy(), stagingWriter, repository,
                            ProxySpaces.Admission(),
                            new FakeLogger<PairedMovProxyWriter>()),
                        new CaptureZones(DateTimeZoneProviders.Tzdb, DateTimeZone.Utc, new FakeLogger<CaptureZones>())),
                ],
                new IngestionSaver(Substitute.For<IUnitOfWork>(), repository, new Arrival(clock)),
                new FakeLogger<PersistenceMiddleware>()),
        ];
        var context = new IngestionContext
        {
            Item = item,
            Original = FakeOriginalFiles.AsFound(fileSystem, item.AbsolutePath),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            AssetId = Guid.NewGuid(),
            ContentHash = "0123456789abcdef",
            Classification = Classifications.Of(FileOutcome.New),
            Extracted = ExtractedMedia.Empty,
        };

        await IngestionPipelineBuilder.Build(middlewares, new FakeLogger())(context, CancellationToken.None);

        return new(
            persisted,
            proxyRows,
            fileSystem.AllFiles.Where(path => path.StartsWith(StoragePath.ProxiesRoot + "/", StringComparison.Ordinal))
                .Select(path => Path.GetFileName(path)));
    }

    [Fact]
    public async Task NewImage_IsPersistedWithItsBlurhashAndNoBlurhashProxyAsync()
    {
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/data/originals/mira/photo.jpg"] = new(Jpeg()),
        });

        var ingested = await IngestNewAsync(
            new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image), fileSystem, Substitute.For<IVideoFrameExtractor>());

        ingested.Asset.Should().NotBeNull();
        ingested.Asset.Metadata!.Blurhash.Should().HaveLength(28);
        ingested.ProxyRows.Should().OnlyContain(p => p.AssetId == ingested.Asset.Id);
        ingested.ProxyRows.Select(p => p.ProxyType).Should().BeEquivalentTo([ProxyType.Thumbnail, ProxyType.FullPreview]);
        ingested.ProxyFileNames.Should().BeEquivalentTo("thumbnail.jpg", "preview.jpg");
    }

    [Fact]
    public async Task NewVideo_IsPersistedWithItsPosterBlurhashAndWebVideoAsync()
    {
        var frameExtractor = Substitute.For<IVideoFrameExtractor>();
        frameExtractor.ExtractAsync(new VideoInput("/proc/held/data/originals/mira/clip.mov", "mov"), Arg.Any<CancellationToken>())
            .Returns(_ => new UprightImage(new MagickImage(MagickColors.CornflowerBlue, 64, 36)));

        var ingested = await IngestNewAsync(
            new SingleFileItem("/data/originals/mira/clip.mov", "clip.mov", MediaType.Video), new MockFileSystem(), frameExtractor);

        ingested.Asset.Should().NotBeNull();
        ingested.Asset.MediaType.Should().Be(MediaType.Video);
        ingested.Asset.Metadata!.Blurhash.Should().HaveLength(28);
        ingested.ProxyRows.Should().OnlyContain(p => p.AssetId == ingested.Asset.Id);
        ingested.ProxyRows.Select(p => p.ProxyType)
            .Should().BeEquivalentTo([ProxyType.Thumbnail, ProxyType.FullPreview, ProxyType.WebVideo]);
        ingested.ProxyFileNames.Should().BeEquivalentTo("thumbnail.jpg", "preview.jpg", "video.mp4");
    }
}
