using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Classification;

public sealed class StoredContentTests
{
    private static readonly Instant FirstSeen = Instant.FromUtc(2025, 1, 1, 0, 0);
    private static readonly Instant Now = Instant.FromUtc(2026, 10, 26, 9, 0);
    private static readonly Guid AssetId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid VideoId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private sealed class TestFixture
    {
        public IMediaAssetRepository Repository { get; } = Substitute.For<IMediaAssetRepository>();
        public IBurstRepository Bursts { get; } = Substitute.For<IBurstRepository>();
        public FakeLogger<StoredContent> Logger { get; } = new();
        public MockFileSystem FileSystem { get; } = new();
        public List<ProxyFile> Added { get; } = [];
        public List<ProxyFile> Removed { get; } = [];
        private static SingleFileItem A => new("/abs/a.jpg", "a.jpg", MediaType.Image);

        public IngestionContext Context { get; } = new()
        {
            Item = A,
            Original = FakeOriginalFiles.PrimaryOf(A),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
        };

        public TestFixture()
        {
            Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => Added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));
            Repository.When(r => r.RemoveProxyFile(Arg.Any<ProxyFile>())).Do(call => Removed.Add(call.Arg<ProxyFile>()));
        }

        public StoredContent Build()
        {
            var clock = Substitute.For<IClock>();
            clock.GetCurrentInstant().Returns(Now);
            return new StoredContent(Repository, Bursts, new SeenInStorage(clock, FileSystem), Logger);
        }
    }

    private static MediaAsset Row(bool softDeleted = false) => new()
    {
        Id = AssetId,
        FilePath = "a.jpg",
        FileName = "a.jpg",
        ContentHash = "0ld",
        MediaType = MediaType.Image,
        Captured = Recorded.At(new LocalDateTime(2019, 3, 4, 5, 6)),
        IsSoftDeleted = softDeleted,
        SoftDeleteReason = softDeleted ? SoftDeleteReason.Missing : null,
        LastSeenInStorage = FirstSeen,
        ArrivedAt = FirstSeen,
        BurstId = Guid.NewGuid(),
    };

    private static ProxyFile Proxy(ProxyType type, string path) => new()
    {
        Id = Guid.NewGuid(),
        AssetId = AssetId,
        ProxyType = type,
        ProxyPath = path,
        SizeBytes = 1,
        CreatedAt = FirstSeen,
    };

    private static CaptureDate InAuckland => new(
        new LocalDateTime(2024, 7, 15, 12, 0), Offset.FromHours(12), CaptureSource.Recorded, "Pacific/Auckland");

    private static MediaDescription Fujifilm => MediaDescription.Unknown with { Width = 640, CameraMake = "Fujifilm" };

    private static AssetContent NewContent(params ProxyFile[] proxies) => new(
        "n3w", InAuckland, MediaType.LivePhoto, Fujifilm, "LEHV6n", proxies);

    // ==========================================================================
    // TakeAsync
    // ==========================================================================

    [Fact]
    public async Task TakeAsync_UndatedContent_MakesTheRowUndatedAsync()
    {
        var fx = new TestFixture();
        var asset = Row();

        await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent() with { Captured = null }, CancellationToken.None);

        asset.Should().BeEquivalentTo(new { ContentHash = "n3w", DateCaptured = (LocalDateTime?)null, Year = (int?)null });
    }

    [Fact]
    public async Task TakeAsync_ContentOfAnUndatedRow_MakesTheRowUndatedAsync()
    {
        var fx = new TestFixture();
        var asset = Row();
        var undated = new MediaAsset { ContentHash = "n3w", MediaType = MediaType.Image };

        await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, AssetContent.Of(undated, []), CancellationToken.None);

        asset.Should().BeEquivalentTo(new { ContentHash = "n3w", DateCaptured = (LocalDateTime?)null });
    }

    [Fact]
    public async Task TakeAsync_ActiveRow_TakesTheContentLeavesItsBurstAndCountsNoRestoreAsync()
    {
        var fx = new TestFixture();
        var asset = Row();

        var wasSoftDeleted = await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent(), CancellationToken.None);

        wasSoftDeleted.Should().BeFalse();
        asset.Should().BeEquivalentTo(new
        {
            ContentHash = "n3w",
            Captured = InAuckland,
            MediaType = MediaType.LivePhoto,
            BurstId = (Guid?)null,
            IsSoftDeleted = false,
            LastSeenInStorage = Now,
        });
        fx.Context.TakeStagedArrivals().Should().ContainSingle().Which.Should().BeSameAs(asset);
        fx.Context.StagedAutoRestored.Should().Be(0);
        await fx.Bursts.Received(1).RemoveCheckAsync(AssetId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TakeAsync_SoftDeletedRow_IsRestoredAndCountedOnceAsync()
    {
        var fx = new TestFixture();
        var asset = Row(softDeleted: true);

        var wasSoftDeleted = await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent(), CancellationToken.None);

        wasSoftDeleted.Should().BeTrue();
        asset.IsSoftDeleted.Should().BeFalse();
        fx.Context.TakeStagedArrivals().Should().ContainSingle().Which.Should().BeSameAs(asset);
        fx.Context.StagedAutoRestored.Should().Be(1);
    }

    [Fact]
    public async Task TakeAsync_RowWithoutMetadata_GetsANewRowWithTheValuesAsync()
    {
        var fx = new TestFixture();
        var asset = Row();

        await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent(), CancellationToken.None);

        asset.Metadata.Should().BeEquivalentTo(new { AssetId, Description = Fujifilm, Blurhash = "LEHV6n" });
    }

    [Fact]
    public async Task TakeAsync_StoredMetadata_IsLoadedAndUpdatedInPlaceAsync()
    {
        var fx = new TestFixture();
        var asset = Row();
        var stored = new Metadata { AssetId = AssetId, Description = MediaDescription.Unknown with { Width = 10, CameraMake = "Old" }, Blurhash = "old" };
        fx.Repository.LoadMetadataAsync(asset, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asset.Metadata = stored;
            return Task.CompletedTask;
        });

        await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent(), CancellationToken.None);

        asset.Metadata.Should().BeSameAs(stored);
        stored.Should().BeEquivalentTo(new { AssetId, Description = Fujifilm, Blurhash = "LEHV6n" });
    }

    [Fact]
    public void Of_StoredRow_TakesItsContentWithACopyOfItsDescription()
    {
        var source = Row();
        source.Metadata = new Metadata { AssetId = AssetId, Description = Fujifilm, Blurhash = "LEHV6n" };

        var content = AssetContent.Of(source, []);

        content.Should().BeEquivalentTo(new
        {
            ContentHash = "0ld",
            Captured = Recorded.At(new LocalDateTime(2019, 3, 4, 5, 6)),
            MediaType = MediaType.Image,
            Description = Fujifilm,
            Blurhash = "LEHV6n",
        });
        content.Description.Should().NotBeSameAs(source.Metadata.Description);
    }

    [Fact]
    public void Of_RowWithoutMetadata_DescribesNothing()
        => AssetContent.Of(Row(), []).Should().BeEquivalentTo(new { Description = MediaDescription.Unknown, Blurhash = (string?)null });

    [Fact]
    public async Task TakeAsync_ContentOfAnotherTrackedRow_SavesBothRowsDescriptionsAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        var movedId = Guid.NewGuid();
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            var atPath = Row();
            atPath.Metadata = new Metadata { AssetId = AssetId, Description = MediaDescription.Unknown with { CameraMake = "Old" } };
            var moved = new MediaAsset
            {
                Id = movedId,
                FilePath = "b.jpg",
                FileName = "b.jpg",
                ContentHash = "m0ved",
                MediaType = MediaType.Image,
                Metadata = new Metadata { AssetId = movedId, Description = Fujifilm },
            };
            seed.MediaAssets.AddRange(atPath, moved);
            await seed.SaveChangesAsync(ct);
        }

        await using (var db = AnichronDbContexts.InMemory(name))
        {
            var repository = new EfMediaAssetRepository(db);
            var atPath = await db.MediaAssets.SingleAsync(a => a.Id == AssetId, ct);
            var moved = await db.MediaAssets.Include(a => a.Metadata).SingleAsync(a => a.Id == movedId, ct);
            var clock = Substitute.For<IClock>();
            await new StoredContent(repository, Substitute.For<IBurstRepository>(), new SeenInStorage(clock, new MockFileSystem()), new FakeLogger<StoredContent>())
                .TakeAsync(new TestFixture().Context, atPath, atPath.FilePath, AssetContent.Of(moved, []), ct);
            await db.SaveChangesAsync(ct);
        }

        await using var reload = AnichronDbContexts.InMemory(name);
        (await reload.Set<Metadata>().ToDictionaryAsync(m => m.AssetId, m => m.Description, ct))
            .Should().BeEquivalentTo(new Dictionary<Guid, MediaDescription> { [AssetId] = Fujifilm, [movedId] = Fujifilm });
    }

    [Fact]
    public async Task TakeAsync_ReplacesTheProxyRowsByTypeAsync()
    {
        var fx = new TestFixture();
        var asset = Row();
        var oldVideo = Proxy(ProxyType.WebVideo, "0l/d/video.mp4");
        asset.ProxyFiles = [oldVideo];
        var thumbnail = Proxy(ProxyType.Thumbnail, "n3/w/thumbnail.jpg");

        await fx.Build().TakeAsync(fx.Context, asset, asset.FilePath, NewContent(thumbnail), CancellationToken.None);

        fx.Added.Should().Equal(thumbnail);
        fx.Removed.Should().Equal(oldVideo);
    }

    // ==========================================================================
    // ReactivateAsync
    // ==========================================================================

    [Fact]
    public async Task ReactivateAsync_SoftDeletedRow_IsActiveSeenNowUncheckedAndCountedAsync()
    {
        var fx = new TestFixture();
        var asset = Row(softDeleted: true);
        var burstId = asset.BurstId;

        var wasSoftDeleted = await fx.Build().ReactivateAsync(fx.Context, asset, asset.FilePath, CancellationToken.None);

        wasSoftDeleted.Should().BeTrue();
        asset.Should().BeEquivalentTo(new
        {
            IsSoftDeleted = false,
            SoftDeleteReason = (SoftDeleteReason?)null,
            LastSeenInStorage = Now,
            BurstId = burstId,
            ContentHash = "0ld",
        });
        fx.Context.TakeStagedArrivals().Should().ContainSingle().Which.Should().BeSameAs(asset);
        fx.Context.StagedAutoRestored.Should().Be(1);
        await fx.Bursts.Received(1).RemoveCheckAsync(AssetId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReactivateAsync_ActiveRow_CountsNothingAsync()
    {
        var fx = new TestFixture();

        var asset = Row();

        var wasSoftDeleted = await fx.Build().ReactivateAsync(fx.Context, asset, "photo.jpg", CancellationToken.None);

        wasSoftDeleted.Should().BeFalse();
        fx.Context.StagedAutoRestored.Should().Be(0);
        fx.Context.TakeStagedArrivals().Should().BeEmpty("a row that was active did not arrive");
    }

    // ==========================================================================
    // RetireAsync
    // ==========================================================================

    private static MediaAsset LivePhoto(TestFixture fx, MediaAsset? video)
    {
        var photo = Row();
        photo.PairedAssetId = VideoId;
        fx.Repository.FindAsync(VideoId, Arg.Any<CancellationToken>()).Returns(video);
        return photo;
    }

    private static MediaAsset Video(bool softDeleted = false) => new()
    {
        Id = VideoId,
        FilePath = "a.mov",
        FileName = "a.mov",
        ContentHash = "m0v",
        MediaType = MediaType.Video,
        IsSoftDeleted = softDeleted,
        SoftDeleteReason = softDeleted ? SoftDeleteReason.Missing : null,
        LastSeenInStorage = FirstSeen,
        ArrivedAt = FirstSeen,
    };

    [Fact]
    public async Task RetireAsync_ActiveRowWithoutVideo_IsSoftDeletedAndCountedOnceAsync()
    {
        var fx = new TestFixture();
        var asset = Row();

        await fx.Build().RetireAsync(fx.Context, asset, SoftDeleteReason.Overwritten, CancellationToken.None);

        asset.Should().BeEquivalentTo(new
        {
            IsSoftDeleted = true,
            SoftDeleteReason = SoftDeleteReason.Overwritten,
            LastSeenInStorage = FirstSeen,
            ContentHash = "0ld",
        });
        fx.Context.TakeStagedArrivals().Should().ContainSingle().Which.Should().BeSameAs(asset);
        fx.Context.StagedSoftDeleted.Should().Be(1);
        await fx.Repository.DidNotReceive().FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        fx.Logger.Collector.Count.Should().Be(0);
    }

    [Fact]
    public async Task RetireAsync_LivePhotosPhoto_TakesItsActiveVideoAlongAndCountsBothAsync()
    {
        var fx = new TestFixture();
        var video = Video();
        var photo = LivePhoto(fx, video);

        await fx.Build().RetireAsync(fx.Context, photo, SoftDeleteReason.Superseded, CancellationToken.None);

        (photo.IsSoftDeleted, photo.SoftDeleteReason, photo.PairedAssetId).Should().Be((true, SoftDeleteReason.Superseded, VideoId));
        video.Should().BeEquivalentTo(new
        {
            IsSoftDeleted = true,
            SoftDeleteReason = SoftDeleteReason.Superseded,
            LastSeenInStorage = FirstSeen,
            FilePath = "a.mov",
        });
        fx.Context.TakeStagedArrivals().Should().Equal([photo, video], ReferenceEquals);
        fx.Context.StagedSoftDeleted.Should().Be(2);
        fx.Logger.Collector.GetSnapshot().Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Level = LogLevel.Information,
            Message = "Soft-deleted asset aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa with its photo, asset "
                + "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee: it is that Live Photo's video.",
        });
    }

    [Fact]
    public async Task RetireAsync_VideoAlreadySoftDeleted_CountsOnlyThePhotoAsync()
    {
        var fx = new TestFixture();
        var video = Video(softDeleted: true);
        var photo = LivePhoto(fx, video);

        await fx.Build().RetireAsync(fx.Context, photo, SoftDeleteReason.Overwritten, CancellationToken.None);

        photo.IsSoftDeleted.Should().BeTrue();
        video.SoftDeleteReason.Should().Be(SoftDeleteReason.Missing, "a row already soft-deleted keeps why it went");
        fx.Context.StagedSoftDeleted.Should().Be(1);
        fx.Logger.Collector.Count.Should().Be(0);
    }

    [Fact]
    public async Task RetireAsync_VideoNeitherTrackedNorActive_CountsOnlyThePhotoAsync()
    {
        var fx = new TestFixture();
        var photo = LivePhoto(fx, video: null);

        await fx.Build().RetireAsync(fx.Context, photo, SoftDeleteReason.Missing, CancellationToken.None);

        photo.IsSoftDeleted.Should().BeTrue();
        fx.Context.StagedSoftDeleted.Should().Be(1);
    }

    [Fact]
    public async Task RetireAsync_RowAlreadySoftDeleted_ChangesAndCountsNothingAsync()
    {
        var fx = new TestFixture();
        var video = Video();
        var photo = LivePhoto(fx, video);
        (photo.IsSoftDeleted, photo.SoftDeleteReason) = (true, SoftDeleteReason.Missing);

        await fx.Build().RetireAsync(fx.Context, photo, SoftDeleteReason.Overwritten, CancellationToken.None);

        photo.SoftDeleteReason.Should().Be(SoftDeleteReason.Missing);
        fx.Context.TakeStagedArrivals().Should().BeEmpty();
        video.IsSoftDeleted.Should().BeFalse();
        fx.Context.StagedSoftDeleted.Should().Be(0);
        await fx.Repository.DidNotReceive().FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
