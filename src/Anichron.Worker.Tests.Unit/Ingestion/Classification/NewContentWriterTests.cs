using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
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
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Classification;

public sealed class NewContentWriterTests
{
    private sealed class TestFixture
    {
        public IMediaAssetRepository Repository { get; } = Substitute.For<IMediaAssetRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public MockFileSystem FileSystem { get; }
        public Instant Now { get; }

        public TestFixture()
        {
            Now = Instant.FromUtc(2026, 5, 19, 10, 0, 0);
            ClockReads = Now;
            var clock = Substitute.For<IClock>();
            clock.GetCurrentInstant().Returns(_ => ClockReads);
            Clock = clock;
            FileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
            {
                ["/abs/photo.jpg"] = new MockFileData([])
                {
                    LastWriteTime = new DateTimeOffset(new DateTime(2023, 6, 15, 12, 0, 0, DateTimeKind.Local)),
                },
            });
        }

        public IClock Clock { get; }

        public Instant ClockReads { get; set; }

        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();

        public IVideoProxyGenerator MovGenerator { get; } = Substitute.For<IVideoProxyGenerator>();

        public NewContentWriter Build()
        {
            MovGenerator.FileName.Returns("video.mp4");
            MovGenerator.ProxyType.Returns(ProxyType.WebVideo);
            MovGenerator.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => FileSystem.File.WriteAllBytesAsync(call.ArgAt<string>(1), [0x01]));
            var stagingWriter = new ProxyStagingWriter(
                FileSystem,
                Clock,
                GuidFactory,
                new FakeLogger<ProxyStagingWriter>());
            var seen = new SeenInStorage(Clock, FileSystem);
            return new(Repository, seen,
                new PairedMovResolver(
                    Repository, new StoredContent(Repository, Substitute.For<IBurstRepository>(), seen, new FakeLogger<StoredContent>()),
                    seen, GuidFactory, new FakeLogger<PairedMovResolver>()),
                new PairedMovProxyWriter(
                    [MovGenerator], new TwoLevelHexShardStrategy(), stagingWriter, Repository,
                    ProxySpaces.Admission(), new FakeLogger<PairedMovProxyWriter>()),
                new CaptureZones(DateTimeZoneProviders.Tzdb, DateTimeZoneProviders.Tzdb["Europe/Berlin"], new FakeLogger<CaptureZones>()));
        }

        public async Task<MediaAsset?> WriteAsync(IngestionContext context)
        {
            await new PersistenceMiddleware([Build()], new IngestionSaver(UnitOfWork, Repository, new Arrival(Clock)), new FakeLogger<PersistenceMiddleware>())
                .InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);
            return context.Asset;
        }
    }

    private static ExtractedMedia DefaultExtracted => new(
        new RecordedDate.ClockTime(new LocalDateTime(2023, 6, 15, 10, 0), null), MediaDescription.Unknown with { Width = 100, Height = 200 });

    private static ExtractedMedia TakenInAuckland(Offset recorded) => new(
        new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 9, 51), recorded),
        MediaDescription.Unknown with { Latitude = -36.8485, Longitude = 174.7633 });

    private static IngestionItem LivePhoto => new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov");

    private static IngestionContext MakeContext(
        IngestionItem? item = null,
        string? contentHash = "deadbeef",
        ExtractedMedia? extracted = null,
        MediaAsset? storedMov = null,
        IFileSystem? files = null)
    {
        var resolvedItem = item ?? new SingleFileItem("/abs/photo.jpg", "photo.jpg", MediaType.Image);
        var isPair = resolvedItem.SecondaryFile is not null;
        var movOutcome = storedMov is null ? FileOutcome.New : FileOutcome.Unchanged;
        return new IngestionContext
        {
            Item = resolvedItem,
            Original = FakeOriginalFiles.PrimaryOf(resolvedItem, files),
            Secondary = FakeOriginalFiles.SecondaryOf(resolvedItem, files),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            AssetId = Guid.NewGuid(),
            ContentHash = contentHash,
            SecondaryHash = isPair ? "cafebabe" : null,
            Classification = new IngestionClassification(
                new FileClassification(FileOutcome.New, null),
                isPair ? new FileClassification(movOutcome, storedMov) : null,
                PairingAction.None),
            Extracted = extracted ?? DefaultExtracted,
        };
    }

    [Fact]
    public void Outcome_IsNew()
        => new TestFixture().Build().Outcomes.Should().Equal(FileOutcome.New);

    // ==========================================================================
    // WriteAsync
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_Always_AddsAssetToRepositoryAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        await fx.WriteAsync(context);

        fx.Repository.Received(1).Add(Arg.Any<MediaAsset>());
    }

    [Fact]
    public async Task WriteAsync_Always_CallsSaveChangesAsync()
    {
        var fx = new TestFixture();

        await fx.WriteAsync(MakeContext());

        await fx.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_Committed_ReturnsTheAddedAssetAsync()
    {
        var fx = new TestFixture();
        MediaAsset? added = null;
        fx.Repository.When(r => r.Add(Arg.Any<MediaAsset>())).Do(call => added = call.Arg<MediaAsset>());

        var asset = await fx.WriteAsync(MakeContext());

        asset.Should().NotBeNull().And.BeSameAs(added);
    }

    [Fact]
    public async Task WriteAsync_WithExifDateCaptured_SetsMonthDayYearFromExifAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.Month.Should().Be(6);
        asset.Day.Should().Be(15);
        asset.Year.Should().Be(2023);
    }

    [Fact]
    public async Task WriteAsync_ExifDateDiffersFromTheFileDate_TheExifDateWinsAsync()
    {
        var fx = new TestFixture();
        var exifDate = new LocalDateTime(2020, 1, 2, 3, 4, 5);
        var context = MakeContext(extracted: DefaultExtracted with { Recorded = new RecordedDate.ClockTime(exifDate, null) });

        var asset = await fx.WriteAsync(context);

        asset!.DateCaptured.Should().Be(exifDate);
        (asset.Year, asset.Month, asset.Day).Should().Be((2020, 1, 2));
    }

    [Fact]
    public async Task WriteAsync_DateAlone_IsStoredAtMidnightAsRecordedDateOnlyOnThatDayAsync()
    {
        var context = MakeContext(extracted: DefaultExtracted with { Recorded = new RecordedDate.DateAlone(new LocalDate(2019, 5, 4)) });

        var asset = await new TestFixture().WriteAsync(context);

        asset!.Captured.Should().Be(new CaptureDate(new LocalDateTime(2019, 5, 4, 0, 0), null, CaptureSource.RecordedDateOnly, null));
        (asset.Year, asset.Month, asset.Day).Should().Be((2019, 5, 4));
    }

    [Fact]
    public async Task WriteAsync_PhotoWithOffsetAndPosition_StoresTheOffsetAndTheZoneThereAsync()
    {
        var asset = await new TestFixture().WriteAsync(MakeContext(extracted: TakenInAuckland(Offset.FromHours(13))));

        asset!.Captured.Should().Be(new CaptureDate(
            new LocalDateTime(2026, 10, 30, 19, 9, 51), Offset.FromHours(13), CaptureSource.Recorded, "Pacific/Auckland"));
    }

    [Fact]
    public async Task WriteAsync_OffsetThatDisagreesWithTheZone_IsStoredUnchangedNextToItAsync()
    {
        var asset = await new TestFixture().WriteAsync(MakeContext(extracted: TakenInAuckland(Offset.FromHours(1))));

        asset!.Captured.Should().Be(new CaptureDate(
            new LocalDateTime(2026, 10, 30, 19, 9, 51), Offset.FromHours(1), CaptureSource.Recorded, "Pacific/Auckland"));
    }

    [Fact]
    public async Task WriteAsync_DatedPhotoWithoutPosition_HasNoZoneAsync()
        => (await new TestFixture().WriteAsync(MakeContext())).Should().BeEquivalentTo(new { CaptureZone = (string?)null, CaptureOffset = (Offset?)null });

    [Fact]
    public async Task WriteAsync_UndatedPhotoWithPosition_HasNoZoneAsync()
    {
        var asset = await new TestFixture().WriteAsync(MakeContext(extracted: TakenInAuckland(Offset.FromHours(13)) with { Recorded = null }));

        asset.Should().BeEquivalentTo(new { Captured = (CaptureDate?)null, CaptureZone = (string?)null });
    }

    private static IngestionContext StandaloneVideo(double? latitude, double? longitude) => MakeContext(
        item: new SingleFileItem("/abs/clip.mp4", "clip.mp4", MediaType.Video),
        extracted: new ExtractedMedia(
            new RecordedDate.Moment(Instant.FromUtc(2026, 10, 30, 6, 10, 45)),
            MediaDescription.Unknown with { Latitude = latitude, Longitude = longitude }));

    [Fact]
    public async Task WriteAsync_VideoRecordedInUtcWithAPosition_IsReadInTheZoneThereAsync()
    {
        var asset = await new TestFixture().WriteAsync(StandaloneVideo(-36.8485, 174.7633));

        asset!.Captured.Should().Be(new CaptureDate(
            new LocalDateTime(2026, 10, 30, 19, 10, 45), null, CaptureSource.RecordedInUtc, "Pacific/Auckland"));
    }

    [Fact]
    public async Task WriteAsync_VideoRecordedInUtcWithoutAPosition_IsReadInTheLibraryZoneAsync()
    {
        var asset = await new TestFixture().WriteAsync(StandaloneVideo(null, null));

        asset!.Captured.Should().Be(new CaptureDate(
            new LocalDateTime(2026, 10, 30, 7, 10, 45), null, CaptureSource.RecordedInUtc, null));
    }

    [Fact]
    public async Task WriteAsync_LivePhoto_ItsVideoTakesThePhotosWholeCaptureDateAsync()
    {
        MediaAsset? movAsset = null;
        var fx = new TestFixture();
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());

        var asset = await fx.WriteAsync(MakeContext(item: LivePhoto, extracted: TakenInAuckland(Offset.FromHours(13))));

        movAsset!.Captured.Should().Be(asset!.Captured).And.Be(new CaptureDate(
            new LocalDateTime(2026, 10, 30, 19, 9, 51), Offset.FromHours(13), CaptureSource.Recorded, "Pacific/Auckland"));
    }

    [Fact]
    public async Task WriteAsync_NewAsset_IsNotSoftDeletedAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.IsSoftDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task WriteAsync_WithoutExifDate_StoresTheFileUndatedAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(extracted: DefaultExtracted with { Recorded = null });

        var asset = await fx.WriteAsync(context);

        asset.Should().BeEquivalentTo(new { DateCaptured = (LocalDateTime?)null, Year = (int?)null, Month = (int?)null, Day = (int?)null });
    }

    [Fact]
    public async Task WriteAsync_Always_SetsLastSeenInStorageFromClockAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.LastSeenInStorage.Should().Be(fx.Now);
    }

    [Fact]
    public async Task WriteAsync_NewRow_ArrivesNowAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.ArrivedAt.Should().Be(fx.Now);
    }

    [Fact]
    public async Task WriteAsync_LivePhoto_ArrivesWhenSavedAfterItsVideoTranscodesAsync()
    {
        var fx = new TestFixture();
        var transcoded = fx.Now.Plus(Duration.FromMinutes(3));
        var context = MakeContext(item: LivePhoto);
        var writer = fx.Build();
        fx.MovGenerator.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                fx.ClockReads = transcoded;
                return fx.FileSystem.File.WriteAllBytesAsync(call.ArgAt<string>(1), [0x01]);
            });

        await new PersistenceMiddleware([writer], new IngestionSaver(fx.UnitOfWork, fx.Repository, new Arrival(fx.Clock)), new FakeLogger<PersistenceMiddleware>())
            .InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Asset!.ArrivedAt.Should().Be(transcoded);
    }

    [Fact]
    public async Task WriteAsync_NewFile_StoresItsModifiedTimeAsync()
    {
        var fx = new TestFixture();
        fx.FileSystem.File.SetLastWriteTimeUtc("/abs/photo.jpg", ModifiedFiles.Photo);

        var asset = await fx.WriteAsync(MakeContext(files: fx.FileSystem));

        asset!.FileModifiedAt.Should().Be(ModifiedFiles.PhotoStored);
    }

    [Fact]
    public async Task WriteAsync_NewLivePhoto_EachHalfStoresItsOwnFilesModifiedTimeAsync()
    {
        MediaAsset? movAsset = null;
        var fx = new TestFixture();
        fx.FileSystem.AddModified("/abs/photo.heic", ModifiedFiles.Photo);
        fx.FileSystem.AddModified("/abs/photo.mov", ModifiedFiles.Video);
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());

        var asset = await fx.WriteAsync(MakeContext(item: LivePhoto, files: fx.FileSystem));

        (asset!.FileModifiedAt, movAsset!.FileModifiedAt).Should().Be((ModifiedFiles.PhotoStored, ModifiedFiles.VideoStored));
    }

    [Fact]
    public async Task WriteAsync_UndatedNewFile_TakesNoCaptureDateFromItsModifiedTimeAsync()
    {
        var fx = new TestFixture();
        fx.FileSystem.File.SetLastWriteTimeUtc("/abs/photo.jpg", ModifiedFiles.Photo);

        var asset = await fx.WriteAsync(MakeContext(extracted: DefaultExtracted with { Recorded = null }, files: fx.FileSystem));

        asset.Should().BeEquivalentTo(new { Captured = (CaptureDate?)null, FileModifiedAt = ModifiedFiles.PhotoStored });
    }

    [Fact]
    public async Task WriteAsync_Always_SetsMetadataFromExifAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.Metadata!.Description.Should().Be(MediaDescription.Unknown with { Width = 100, Height = 200 });
    }

    [Fact]
    public async Task WriteAsync_Always_SetsMetadataBlurhashFromContextAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();
        context.Blurhash = "LEHV6nWB2yk8pyo0adR*.7kCMdnj";

        var asset = await fx.WriteAsync(context);

        asset!.Metadata!.Blurhash.Should().Be("LEHV6nWB2yk8pyo0adR*.7kCMdnj");
    }

    [Fact]
    public async Task WriteAsync_SingleFileItem_UsesItemMediaTypeAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(item: new SingleFileItem("/abs/video.mp4", "video.mp4", MediaType.Video));

        var asset = await fx.WriteAsync(context);

        asset!.MediaType.Should().Be(MediaType.Video);
    }

    [Fact]
    public async Task WriteAsync_Always_SetsContentHashFromContextAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(contentHash: "deadbeef");

        var asset = await fx.WriteAsync(context);

        asset!.ContentHash.Should().Be("deadbeef");
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_HeicHasLivePhotoMediaTypeAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        var asset = await fx.WriteAsync(context);

        asset!.MediaType.Should().Be(MediaType.LivePhoto);
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_AddsTwoAssetsToRepositoryAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        await fx.WriteAsync(context);

        fx.Repository.Received(2).Add(Arg.Any<MediaAsset>());
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_MovHasVideoMediaTypeAsync()
    {
        MediaAsset? movAsset = null;
        var fx = new TestFixture();
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        await fx.WriteAsync(context);

        movAsset.Should().NotBeNull();
        movAsset.ContentHash.Should().Be("cafebabe");
        movAsset.IsSoftDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairWithoutExifDate_LeavesBothHalvesUndatedAsync()
    {
        MediaAsset? movAsset = null;
        var fx = new TestFixture();
        fx.FileSystem.AddFile("/abs/photo.heic", new MockFileData([])
        {
            LastWriteTime = new DateTimeOffset(new DateTime(2021, 3, 4, 8, 0, 0, DateTimeKind.Local)),
        });
        fx.FileSystem.AddFile("/abs/photo.mov", new MockFileData([])
        {
            LastWriteTime = new DateTimeOffset(new DateTime(2021, 3, 5, 9, 0, 0, DateTimeKind.Local)),
        });
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"),
            extracted: DefaultExtracted with { Recorded = null });

        var asset = await fx.WriteAsync(context);

        asset!.DateCaptured.Should().BeNull();
        movAsset.Should().BeEquivalentTo(new { DateCaptured = (LocalDateTime?)null, Year = (int?)null });
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_HeicPairedAssetIdPointsToMovAsync()
    {
        MediaAsset? movAsset = null;
        var fx = new TestFixture();
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        var asset = await fx.WriteAsync(context);

        asset!.PairedAssetId.Should().Be(movAsset!.Id);
    }

    [Fact]
    public async Task WriteAsync_Always_UsesContextAssetIdForPrimaryAssetAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();

        var asset = await fx.WriteAsync(context);

        asset!.Id.Should().Be(context.AssetId);
    }

    [Fact]
    public async Task WriteAsync_Always_AddsTheContextsProxyFilesToTheRepositoryAsync()
    {
        var fx = new TestFixture();
        var added = new List<ProxyFile>();
        fx.Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));
        var context = MakeContext();
        var proxyFile = new ProxyFile { Id = Guid.NewGuid(), AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail };
        context.AddProxyFile(proxyFile);

        await fx.WriteAsync(context);

        added.Should().ContainSingle(p => p.Id == proxyFile.Id);
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_UsesGuidFactoryForSecondaryAssetIdAsync()
    {
        var fx = new TestFixture();
        var expectedId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        fx.GuidFactory.NewGuid().Returns(expectedId);
        MediaAsset? movAsset = null;
        fx.Repository.When(r => r.Add(Arg.Is<MediaAsset>(a => a.MediaType == MediaType.Video)))
            .Do(call => movAsset = call.Arg<MediaAsset>());
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        await fx.WriteAsync(context);

        movAsset!.Id.Should().Be(expectedId);
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairWithMovAlreadyPersisted_PairsHeicToExistingMovAsync()
    {
        var fx = new TestFixture();
        var existingMov = new MediaAsset
        {
            Id = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            ContentHash = "cafebabe",
            ProxyFiles = [new ProxyFile { ProxyType = ProxyType.WebVideo }],
        };
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"),
            storedMov: existingMov);

        var asset = await fx.WriteAsync(context);

        fx.Repository.Received(1).Add(Arg.Any<MediaAsset>());
        fx.Repository.Received(1).Add(Arg.Is<MediaAsset>(a => a.Id == context.AssetId));
        asset!.PairedAssetId.Should().Be(existingMov.Id);
        existingMov.DateCaptured.Should().Be(default);
        await fx.MovGenerator.DidNotReceive().TranscodeAsync(
            Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        fx.Repository.DidNotReceive().AddProxyFiles(Arg.Is<IEnumerable<ProxyFile>>(rows => rows.Any()));
    }

    [Fact]
    public async Task WriteAsync_LivePhotoWhoseVideoCopiesAnotherRow_LeavesThePhotoUnpairedAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));
        context.Classification = context.Classification! with
        {
            Secondary = new FileClassification(FileOutcome.DuplicateCopy, new MediaAsset { Id = Guid.NewGuid(), ContentHash = "cafebabe" }),
        };

        var asset = await fx.WriteAsync(context);

        asset!.PairedAssetId.Should().BeNull();
        fx.Repository.Received(1).Add(Arg.Any<MediaAsset>());
        await fx.MovGenerator.DidNotReceive().TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_VideoOverwrittenByAMove_RetiresTheMovedRowBeforeSavingAsync()
    {
        var fx = new TestFixture();
        fx.UnitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<Task>>()());
        var holder = new MediaAsset { Id = Guid.NewGuid(), ContentHash = "cafebabe", ProxyFiles = [new ProxyFile { ProxyType = ProxyType.WebVideo }] };
        var moved = new MediaAsset { Id = Guid.NewGuid(), IsSoftDeleted = true, SoftDeleteReason = SoftDeleteReason.Missing };
        var context = MakeContext(item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));
        context.Classification = context.Classification! with
        {
            Secondary = new FileClassification(FileOutcome.OverwrittenByMove, holder, Retired: moved),
        };

        var asset = await fx.WriteAsync(context);

        asset!.PairedAssetId.Should().Be(holder.Id);
        holder.DateCaptured.Should().Be(new LocalDateTime(2023, 6, 15, 10, 0));
        await fx.Repository.Received(1).SoftDeleteAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { moved.Id })), SoftDeleteReason.Missing, Arg.Any<ArrivalStamp>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteAsync_LivePhotoPairItem_TranscodesTheMovAsTheMovsOwnProxyAsync()
    {
        var fx = new TestFixture();
        var movId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        fx.GuidFactory.NewGuid().Returns(movId, Guid.Parse("99999999-9999-9999-9999-999999999999"));
        var added = new List<ProxyFile>();
        fx.Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));

        var asset = await fx.WriteAsync(context);

        await fx.MovGenerator.Received(1).TranscodeAsync(new VideoInput("/proc/held/abs/photo.mov", "mov"), Arg.Any<string>(), Arg.Any<CancellationToken>());
        var row = added.Should().ContainSingle().Which;
        row.AssetId.Should().Be(movId);
        row.ProxyType.Should().Be(ProxyType.WebVideo);
        asset!.ProxyFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task WriteAsync_Always_AddsOnlyTheAssetsOwnProxyFilesAsync()
    {
        var fx = new TestFixture();
        var added = new List<ProxyFile>();
        fx.Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));
        var context = MakeContext();
        var own = new ProxyFile { Id = Guid.NewGuid(), AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail };
        context.AddProxyFile(own);
        context.AddProxyFile(new ProxyFile { Id = Guid.NewGuid(), AssetId = Guid.NewGuid(), ProxyType = ProxyType.WebVideo });

        await fx.WriteAsync(context);

        added.Should().ContainSingle().Which.Should().BeSameAs(own);
    }

    // ==========================================================================
    // WriteAsync — unique violations
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_ActiveHashConflictWithPersistedPrimary_SkipsWithoutThrowingAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation(MediaAssetIndexNames.ActiveContentHashUnique));
        fx.Repository.FindByHashAsync("deadbeef", context.Config.Id, Arg.Any<CancellationToken>())
            .Returns(new MediaAsset { ContentHash = "deadbeef" });

        var asset = await fx.WriteAsync(context);

        asset.Should().BeNull();
    }

    [Fact]
    public async Task WriteAsync_ActiveHashConflictWithoutPersistedPrimary_RethrowsAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation(MediaAssetIndexNames.ActiveContentHashUnique));
        fx.Repository.FindByHashAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((MediaAsset?)null);

        var act = () => fx.WriteAsync(context);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Theory]
    [InlineData(MediaAssetIndexNames.ActiveContentHashUnique)]
    [InlineData(ProxyFileIndexNames.OnePerAssetAndType)]
    public async Task WriteAsync_PairLosesTheRaceForItsMov_ReleasesTheMovsProxiesBeforeRethrowingAsync(string constraintName)
    {
        var fx = new TestFixture();
        var movId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        fx.GuidFactory.NewGuid().Returns(movId);
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));
        var heicProxy = new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail };
        context.AddProxyFile(heicProxy);
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(DatabaseErrors.UniqueViolation(constraintName));

        var act = () => fx.WriteAsync(context);

        await act.Should().ThrowAsync<DbUpdateException>();
        context.ProxyFiles().Should().ContainSingle().Which.Should().BeSameAs(heicProxy);
    }

    [Fact]
    public async Task WriteAsync_PairFailsForAnotherReason_KeepsTheMovsProxiesForCompensationAsync()
    {
        var fx = new TestFixture();
        var movId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        fx.GuidFactory.NewGuid().Returns(movId);
        var context = MakeContext(
            item: new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov"));
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation("IX_MediaAssets_StorageConfigId_FilePath"));

        var act = () => fx.WriteAsync(context);

        await act.Should().ThrowAsync<DbUpdateException>();
        context.ProxyFiles().Should().ContainSingle(p => p.AssetId == movId);
    }

    [Fact]
    public async Task WriteAsync_OtherUniqueViolation_RethrowsWithoutLookupAsync()
    {
        var fx = new TestFixture();
        var context = MakeContext();
        fx.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation("IX_MediaAssets_StorageConfigId_FilePath"));

        var act = () => fx.WriteAsync(context);

        await act.Should().ThrowAsync<DbUpdateException>();
        await fx.Repository.DidNotReceive()
            .FindByHashAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
