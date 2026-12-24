using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using NSubstitute.ExceptionExtensions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Classification;

public sealed class ContentChangedWriterTests
{
    private static readonly Guid StoredId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid MovId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid BurstId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Instant FirstSeen = Instant.FromUtc(2024, 1, 1, 0, 0, 0);
    private static readonly Instant Now = Instant.FromUtc(2026, 5, 19, 10, 0, 0);

    private static MediaDescription EditedDescription => new(
        Width: 4032,
        Height: 3024,
        Orientation: 6,
        Latitude: 35.68,
        Longitude: 139.69,
        CameraMake: "Fujifilm",
        CameraModel: "X100V",
        LensModel: "23mm F2",
        DurationInSeconds: 3);

    private static ExtractedMedia Edited => new(new RecordedDate.ClockTime(new LocalDateTime(2022, 8, 9, 7, 30), Offset.FromHours(9)), EditedDescription);

    private sealed class TestFixture
    {
        public IMediaAssetRepository Repository { get; } = Substitute.For<IMediaAssetRepository>();
        public IBurstRepository Bursts { get; } = Substitute.For<IBurstRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        public IVideoProxyGenerator MovGenerator { get; } = Substitute.For<IVideoProxyGenerator>();
        public MockFileSystem FileSystem { get; } = new();
        public List<ProxyFile> Added { get; } = [];
        public List<ProxyFile> Removed { get; } = [];
        public FakeLogger<ContentChangedWriter> Logger { get; } = new();
        public Metadata StoredMetadata { get; } = new() { AssetId = StoredId, Description = MediaDescription.Unknown with { Width = 10, Height = 10, CameraMake = "Old" } };
        public MediaAsset Stored { get; }

        public TestFixture()
        {
            Stored = new MediaAsset
            {
                Id = StoredId,
                StorageConfigId = Guid.NewGuid(),
                BurstId = BurstId,
                FilePath = "2022/photo.jpg",
                FileName = "photo.jpg",
                ContentHash = "0ldc0ntent",
                MediaType = MediaType.Image,
                LastSeenInStorage = FirstSeen,
                Captured = Recorded.At(new LocalDateTime(2019, 3, 4, 5, 6)),
                ProxyFiles =
                [
                    OldProxy(ProxyType.Thumbnail, "0l/old/thumbnail.jpg"),
                    OldProxy(ProxyType.FullPreview, "0l/old/preview.jpg"),
                ],
                Interactions = [new AssetInteraction { AssetId = StoredId, UserId = Guid.NewGuid(), IsStarred = true }],
            };
            Repository.LoadMetadataAsync(Stored, Arg.Any<CancellationToken>())
                .Returns(_ =>
                {
                    Stored.Metadata = StoredMetadata;
                    return Task.CompletedTask;
                });
            Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => Added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));
            Repository.When(r => r.RemoveProxyFile(Arg.Any<ProxyFile>())).Do(call => Removed.Add(call.Arg<ProxyFile>()));
        }

        public ContentChangedWriter Build()
        {
            var clock = Substitute.For<IClock>();
            clock.GetCurrentInstant().Returns(Now);
            MovGenerator.FileName.Returns("video.mp4");
            MovGenerator.ProxyType.Returns(ProxyType.WebVideo);
            MovGenerator.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => FileSystem.File.WriteAllBytesAsync(call.ArgAt<string>(1), [0x01]));
            var stagingWriter = new ProxyStagingWriter(FileSystem, clock, GuidFactory, new FakeLogger<ProxyStagingWriter>());
            var storedContent = new StoredContent(Repository, Bursts, new SeenInStorage(clock, FileSystem), new FakeLogger<StoredContent>());
            return new(storedContent,
                new PairedMovResolver(Repository, storedContent, new SeenInStorage(clock, FileSystem), GuidFactory, new FakeLogger<PairedMovResolver>()),
                new PairedMovProxyWriter(
                    [MovGenerator], new TwoLevelHexShardStrategy(), stagingWriter, Repository,
                    ProxySpaces.Admission(), new FakeLogger<PairedMovProxyWriter>()),
                new CaptureZones(DateTimeZoneProviders.Tzdb, DateTimeZone.Utc, new FakeLogger<CaptureZones>()),
                Logger);
        }

        public IngestionContext Context(IngestionItem? item = null, MediaAsset? storedMov = null)
        {
            var resolvedItem = item ?? new SingleFileItem("/abs/2022/photo.jpg", "2022/photo.jpg", MediaType.Image);
            var isPair = resolvedItem.SecondaryFile is not null;
            return new IngestionContext
            {
                Item = resolvedItem,
                Original = FakeOriginalFiles.PrimaryOf(resolvedItem, FileSystem),
                Secondary = FakeOriginalFiles.SecondaryOf(resolvedItem, FileSystem),
                Config = new UserStorageConfig { Id = Stored.StorageConfigId, UserId = Guid.NewGuid(), RootPath = "/abs" },
                AttemptId = Guid.NewGuid(),
                Space = ProxySpaces.Roomy(),
                AssetId = StoredId,
                ContentHash = "n3wc0ntent",
                SecondaryHash = isPair ? "cafebabe" : null,
                Classification = new IngestionClassification(
                    new FileClassification(FileOutcome.ContentChanged, Stored),
                    isPair ? new FileClassification(FileOutcome.Unchanged, storedMov) : null,
                    PairingAction.None),
                Extracted = Edited,
                Blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
            };
        }

        public async Task<MediaAsset?> WriteAsync(IngestionContext context)
        {
            await new PersistenceMiddleware([Build()], new IngestionSaver(UnitOfWork, Repository, new Arrival(Substitute.For<IClock>())), new FakeLogger<PersistenceMiddleware>())
                .InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);
            return context.Asset;
        }

        private static ProxyFile OldProxy(ProxyType type, string path) => new()
        {
            Id = Guid.NewGuid(),
            AssetId = StoredId,
            ProxyType = type,
            ProxyPath = path,
            SizeBytes = 1,
            CreatedAt = FirstSeen,
        };
    }

    private static ProxyFile NewProxy(ProxyType type, string path, Guid? owner = null) => new()
    {
        Id = Guid.NewGuid(),
        AssetId = owner ?? StoredId,
        ProxyType = type,
        ProxyPath = path,
        SizeBytes = 2048,
        CreatedAt = Now,
    };

    [Fact]
    public void Outcome_IsContentChanged()
        => new TestFixture().Build().Outcomes.Should().Equal(FileOutcome.ContentChanged, FileOutcome.AutoRestoredContentChanged);

    // ==========================================================================
    // The row
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_KeepsTheStoredRowAndItsIdentityAsync()
    {
        var fx = new TestFixture();
        var interactions = fx.Stored.Interactions.ToList();

        var asset = await fx.WriteAsync(fx.Context());

        asset.Should().BeSameAs(fx.Stored);
        asset.Id.Should().Be(StoredId);
        asset.FilePath.Should().Be("2022/photo.jpg");
        asset.Interactions.Should().Equal(interactions);
        fx.Repository.DidNotReceive().Add(Arg.Any<MediaAsset>());
    }

    [Fact]
    public async Task WriteAsync_SoftDeletedRowAtThePath_IsAutoRestoredWithTheNewContentAsync()
    {
        var fx = new TestFixture();
        fx.Stored.IsSoftDeleted = true;
        var context = fx.Context();

        var asset = await fx.WriteAsync(context);

        asset.Should().BeEquivalentTo(new { Id = StoredId, IsSoftDeleted = false, ContentHash = "n3wc0ntent" });
        (context.SoftDeleted, context.AutoRestored).Should().Be((0, 1));
        fx.Logger.Collector.GetSnapshot().Should().Contain(r => r.Message
            == "Auto-restored asset eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee at 2022/photo.jpg with its new content.");
    }

    [Fact]
    public async Task WriteAsync_ActiveRow_CountsNoAutoRestoreAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();

        await fx.WriteAsync(context);

        context.AutoRestored.Should().Be(0);
        fx.Logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.StartsWith("Auto-restored", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_ClearsTheBurstMarkSoTheEditedPhotoIsCheckedAgainAsync()
    {
        var fx = new TestFixture();

        var asset = await fx.WriteAsync(fx.Context());

        asset!.BurstId.Should().BeNull();
        await fx.Bursts.Received(1).RemoveCheckAsync(StoredId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_EditedFile_StoresItsNewModifiedTimeAsync()
    {
        var fx = new TestFixture();
        fx.FileSystem.AddModified("/abs/2022/photo.jpg", ModifiedFiles.Photo);

        var asset = await fx.WriteAsync(fx.Context());

        asset!.FileModifiedAt.Should().Be(ModifiedFiles.PhotoStored);
    }

    [Fact]
    public async Task WriteAsync_DescribesTheNewContentAsync()
    {
        var fx = new TestFixture();

        var asset = await fx.WriteAsync(fx.Context(new SingleFileItem("/abs/2022/photo.jpg", "2022/photo.jpg", MediaType.Video)));

        asset!.ContentHash.Should().Be("n3wc0ntent");
        asset.Captured.Should().Be(new CaptureDate(new LocalDateTime(2022, 8, 9, 7, 30), Offset.FromHours(9), CaptureSource.Recorded, "Asia/Tokyo"));
        (asset.Year, asset.Month, asset.Day).Should().Be((2022, 8, 9));
        asset.MediaType.Should().Be(MediaType.Video);
        asset.LastSeenInStorage.Should().Be(Now);
    }

    [Fact]
    public async Task WriteAsync_NewContentRecordsNoDate_KeepsTheStoredCaptureDateAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        context.Extracted = Edited with { Recorded = null };

        var asset = await fx.WriteAsync(context);

        asset!.Captured.Should().Be(new CaptureDate(new LocalDateTime(2019, 3, 4, 5, 6), null, CaptureSource.Recorded, null));
        (asset.Year, asset.Month, asset.Day).Should().Be((2019, 3, 4));
        asset.ContentHash.Should().Be("n3wc0ntent");
    }

    [Fact]
    public async Task WriteAsync_UndatedRowAndNewContentRecordsNoDate_StaysUndatedAsync()
    {
        var fx = new TestFixture();
        fx.Stored.Captured = null;
        var context = fx.Context();
        context.Extracted = Edited with { Recorded = null };

        var asset = await fx.WriteAsync(context);

        asset!.Captured.Should().BeNull();
        asset.DateCaptured.Should().BeNull();
    }

    [Fact]
    public async Task WriteAsync_RewritesEveryMetadataFieldOnTheLoadedRowAsync()
    {
        var fx = new TestFixture();

        var asset = await fx.WriteAsync(fx.Context());

        asset!.Metadata.Should().BeSameAs(fx.StoredMetadata);
        asset.Metadata.Should().BeEquivalentTo(new
        {
            AssetId = StoredId,
            Description = EditedDescription,
            Blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
        });
    }

    [Fact]
    public async Task WriteAsync_RowWithoutMetadata_GivesItAMetadataRowAsync()
    {
        var fx = new TestFixture();
        fx.Repository.LoadMetadataAsync(fx.Stored, Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var asset = await fx.WriteAsync(fx.Context());

        asset!.Metadata.Should().NotBeNull();
        asset.Metadata.AssetId.Should().Be(StoredId);
        asset.Metadata.Description.Should().Be(EditedDescription);
    }

    // ==========================================================================
    // Proxy rows
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_RegeneratedType_UpdatesTheExistingRowInPlaceAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        var thumbnailRow = fx.Stored.ProxyFiles.Single(p => p.ProxyType == ProxyType.Thumbnail);
        var previewRow = fx.Stored.ProxyFiles.Single(p => p.ProxyType == ProxyType.FullPreview);
        var thumbnailId = thumbnailRow.Id;
        context.AddProxyFile(NewProxy(ProxyType.Thumbnail, "n3/new/thumbnail.jpg"));
        context.AddProxyFile(NewProxy(ProxyType.FullPreview, "n3/new/preview.jpg"));

        await fx.WriteAsync(context);

        thumbnailRow.Id.Should().Be(thumbnailId);
        thumbnailRow.Should().BeEquivalentTo(new { ProxyPath = "n3/new/thumbnail.jpg", SizeBytes = 2048L, CreatedAt = Now });
        previewRow.ProxyPath.Should().Be("n3/new/preview.jpg");
        fx.Added.Should().BeEmpty();
        fx.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task WriteAsync_TypeTheRowLacked_IsAddedAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        var webVideo = NewProxy(ProxyType.WebVideo, "n3/new/video.mp4");
        context.AddProxyFile(NewProxy(ProxyType.Thumbnail, "n3/new/thumbnail.jpg"));
        context.AddProxyFile(NewProxy(ProxyType.FullPreview, "n3/new/preview.jpg"));
        context.AddProxyFile(webVideo);

        await fx.WriteAsync(context);

        fx.Added.Should().ContainSingle().Which.Should().BeSameAs(webVideo);
    }

    [Fact]
    public async Task WriteAsync_TypeNoLongerGenerated_IsRemovedAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        var previewRow = fx.Stored.ProxyFiles.Single(p => p.ProxyType == ProxyType.FullPreview);
        context.AddProxyFile(NewProxy(ProxyType.Thumbnail, "n3/new/thumbnail.jpg"));

        await fx.WriteAsync(context);

        fx.Removed.Should().ContainSingle().Which.Should().BeSameAs(previewRow);
    }

    [Fact]
    public async Task WriteAsync_ProxiesOfAnotherOwner_AreNotAttachedToTheRowAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        var thumbnailRow = fx.Stored.ProxyFiles.Single(p => p.ProxyType == ProxyType.Thumbnail);
        context.AddProxyFile(NewProxy(ProxyType.Thumbnail, "n3/new/thumbnail.jpg"));
        context.AddProxyFile(NewProxy(ProxyType.FullPreview, "n3/new/preview.jpg"));
        context.AddProxyFile(NewProxy(ProxyType.Thumbnail, "ca/mov/thumbnail.jpg", owner: MovId));

        await fx.WriteAsync(context);

        thumbnailRow.ProxyPath.Should().Be("n3/new/thumbnail.jpg");
        fx.Added.Should().BeEmpty();
    }

    // ==========================================================================
    // Live Photo
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_EditedHeic_StaysPairedToItsStoredMovAsync()
    {
        var fx = new TestFixture();
        fx.Stored.PairedAssetId = MovId;
        var mov = new MediaAsset
        {
            Id = MovId,
            ContentHash = "cafebabe",
            ProxyFiles = [new ProxyFile { ProxyType = ProxyType.WebVideo }],
        };
        var context = fx.Context(
            new LivePhotoPairItem("/abs/2022/live.heic", "2022/live.heic", "/abs/2022/live.mov", "2022/live.mov"), mov);

        var asset = await fx.WriteAsync(context);

        asset!.PairedAssetId.Should().Be(MovId);
        asset.MediaType.Should().Be(MediaType.LivePhoto);
        fx.Repository.DidNotReceive().Add(Arg.Any<MediaAsset>());
        await fx.MovGenerator.DidNotReceive().TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_EditedLivePhotoRecordsNoDate_ItsEditedMovFollowsTheKeptDateAsync()
    {
        var fx = new TestFixture();
        fx.Stored.PairedAssetId = MovId;
        var mov = new MediaAsset
        {
            Id = MovId,
            ContentHash = "cafebabe",
            ProxyFiles = [new ProxyFile { ProxyType = ProxyType.WebVideo }],
        };
        var context = fx.Context(
            new LivePhotoPairItem("/abs/2022/live.heic", "2022/live.heic", "/abs/2022/live.mov", "2022/live.mov"), mov);
        context.Classification = context.Classification! with { Secondary = new FileClassification(FileOutcome.ContentChanged, mov) };
        context.Extracted = Edited with { Recorded = null };

        await fx.WriteAsync(context);

        mov.Captured.Should().Be(new CaptureDate(new LocalDateTime(2019, 3, 4, 5, 6), null, CaptureSource.Recorded, null));
    }

    [Fact]
    public async Task WriteAsync_EditedHeicBesideAnotherVideo_RetiresTheVideoItLetsGoOfAndCountsItAsync()
    {
        var fx = new TestFixture();
        var letGo = new MediaAsset { Id = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"), FilePath = "2022/old.mov", IsLivePhotoVideo = true };
        fx.Stored.PairedAssetId = letGo.Id;
        fx.Repository.FindAsync(letGo.Id, Arg.Any<CancellationToken>()).Returns(letGo);
        var mov = new MediaAsset { Id = MovId, ContentHash = "cafebabe", ProxyFiles = [new ProxyFile { ProxyType = ProxyType.WebVideo }] };
        var context = fx.Context(
            new LivePhotoPairItem("/abs/2022/live.heic", "2022/live.heic", "/abs/2022/live.mov", "2022/live.mov"), mov);

        var asset = await fx.WriteAsync(context);

        (asset!.PairedAssetId, mov.IsLivePhotoVideo, letGo.IsSoftDeleted).Should().Be((MovId, true, true));
        context.SoftDeleted.Should().Be(1);
    }

    // ==========================================================================
    // Saving
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_SavesOnceAsync()
    {
        var fx = new TestFixture();

        await fx.WriteAsync(fx.Context());

        await fx.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_AnotherConsumerCommittedTheNewContentFirst_SkipsWithoutThrowingAsync()
    {
        var fx = new TestFixture();
        var context = fx.Context();
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation(MediaAssetIndexNames.ActiveContentHashUnique));
        fx.Repository.FindByHashAsync("n3wc0ntent", context.Config.Id, Arg.Any<CancellationToken>())
            .Returns(new MediaAsset { ContentHash = "n3wc0ntent" });

        var asset = await fx.WriteAsync(context);

        asset.Should().BeNull();
    }

    [Fact]
    public async Task WriteAsync_SoftDeletedRowLosesTheRaceForTheNewContent_CountsNoAutoRestoreAsync()
    {
        var fx = new TestFixture();
        fx.Stored.IsSoftDeleted = true;
        var context = fx.Context();
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation(MediaAssetIndexNames.ActiveContentHashUnique));
        fx.Repository.FindByHashAsync("n3wc0ntent", context.Config.Id, Arg.Any<CancellationToken>())
            .Returns(new MediaAsset { ContentHash = "n3wc0ntent" });

        await fx.WriteAsync(context);

        context.AutoRestored.Should().Be(0);
    }

    [Fact]
    public async Task WriteAsync_SaveFailsForAnotherReason_RethrowsAsync()
    {
        var fx = new TestFixture();
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation("IX_MediaAssets_StorageConfigId_FilePath"));

        var act = () => fx.WriteAsync(fx.Context());

        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
